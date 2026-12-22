package main

import (
	"bufio"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"runtime"
	"strconv"
	"strings"
	"sync"
	"time"
)

// ---------------------------------------------------------------------------
// Qualidades e cookies (a ordem aqui é a ordem na página)
// ---------------------------------------------------------------------------

type qualityOption struct {
	Name   string
	Format string
	Audio  string
}

var qualityOptions = []qualityOption{
	{"Melhor qualidade disponível (vídeo + áudio)", "bv*+ba/b", ""},
	{"Até 2160p (4K)", "bv*[height<=2160]+ba/b[height<=2160]", ""},
	{"Até 1440p", "bv*[height<=1440]+ba/b[height<=1440]", ""},
	{"Até 1080p (Full HD)", "bv*[height<=1080]+ba/b[height<=1080]", ""},
	{"Até 720p", "bv*[height<=720]+ba/b[height<=720]", ""},
	{"Até 480p", "bv*[height<=480]+ba/b[height<=480]", ""},
	{"Só áudio — MP3", "", "mp3"},
	{"Só áudio — M4A", "", "m4a"},
	{"Só áudio — melhor, formato original", "", "best"},
}

func qualityNames() []string {
	names := make([]string, len(qualityOptions))
	for i, q := range qualityOptions {
		names[i] = q.Name
	}
	return names
}

// Índice 0 = nenhum; os demais são os nomes que o yt-dlp entende.
var cookieBrowsers = []string{"Nenhum", "firefox", "chrome", "edge", "brave", "opera", "vivaldi"}

func cookieNames() []string {
	names := make([]string, len(cookieBrowsers))
	for i, c := range cookieBrowsers {
		if c == "Nenhum" {
			names[i] = c
		} else {
			names[i] = strings.ToUpper(c[:1]) + c[1:]
		}
	}
	return names
}

// ---------------------------------------------------------------------------
// Jobs
// ---------------------------------------------------------------------------

type JobOptions struct {
	OutDir  string
	Quality int
	Cookies int
}

type Job struct {
	ID       int
	URL      string
	Title    string
	Status   string
	State    string // waiting, running, done, error, canceled
	Percent  string
	PctValue float64
	Speed    string
	Eta      string
	FilePath string
	Options  JobOptions

	cmd      *exec.Cmd
	canceled bool
}

type JobView struct {
	ID       int     `json:"id"`
	URL      string  `json:"url"`
	Title    string  `json:"title"`
	Status   string  `json:"status"`
	State    string  `json:"state"`
	Percent  string  `json:"percent"`
	PctValue float64 `json:"pctValue"`
	Speed    string  `json:"speed"`
	Eta      string  `json:"eta"`
	FilePath string  `json:"filePath"`
}

func (j *Job) view() JobView {
	return JobView{
		ID: j.ID, URL: j.URL, Title: j.Title, Status: j.Status, State: j.State,
		Percent: j.Percent, PctValue: j.PctValue, Speed: j.Speed, Eta: j.Eta,
		FilePath: j.FilePath,
	}
}

const progressTemplate = "download:SNOW|%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s|%(info.title)s"

// Monta a linha de comando do yt-dlp. Deno entra desde o primeiro dia:
// sem um runtime JS, a extração do YouTube fica degradada (formatos
// faltando, download arrastado).
func buildArguments(job *Job, toolsDir, denoPath string) []string {
	o := job.Options
	args := []string{
		"--newline",
		"--no-colors",
		"--encoding", "utf-8",
		"--ffmpeg-location", toolsDir,
		"--progress-template", progressTemplate,
		"-P", o.OutDir,
		"-o", "%(title).150B [%(id)s].%(ext)s",
		"--windows-filenames",
		"--no-mtime",
		"--retries", "10",
		"--fragment-retries", "10",
		// Vídeos do YouTube vêm em pedaços (DASH); em sequência o download
		// fica lento mesmo com internet boa.
		"--concurrent-fragments", "4",
		// Se o YouTube limitar a velocidade, o yt-dlp detecta e re-extrai
		// as URLs em vez de arrastar até o fim.
		"--throttled-rate", "100K",
		// Se uma live for interrompida, o arquivo continua tocável.
		"--hls-use-mpegts",
	}
	if denoPath != "" {
		args = append(args, "--js-runtimes", "deno:"+denoPath)
	}

	quality := qualityOptions[0]
	if o.Quality >= 0 && o.Quality < len(qualityOptions) {
		quality = qualityOptions[o.Quality]
	}
	if quality.Audio != "" {
		args = append(args, "-x", "--audio-format", quality.Audio, "--audio-quality", "0")
	} else {
		// -S ordena por: maior resolução, depois prefere H.264 e AAC.
		// Sem isso o YouTube entrega áudio Opus, que num .mp4 fica mudo
		// na maioria dos players do Windows.
		args = append(args,
			"-f", quality.Format,
			"-S", "res,vcodec:h264,acodec:m4a",
			"--merge-output-format", "mp4",
		)
	}

	args = append(args, "--no-playlist", "--embed-thumbnail", "--embed-metadata")

	if o.Cookies > 0 && o.Cookies < len(cookieBrowsers) {
		args = append(args, "--cookies-from-browser", cookieBrowsers[o.Cookies])
	}

	args = append(args, "--", job.URL)
	return args
}

var urlPattern = regexp.MustCompile(`https?://[^\s"'<>]+`)

func extractURLs(text string) []string {
	found := urlPattern.FindAllString(text, -1)
	urls := make([]string, 0, len(found))
	seen := map[string]bool{}
	for _, u := range found {
		u = strings.TrimRight(u, ".,;:!?)]}\"'")
		if u == "" || seen[u] {
			continue
		}
		seen[u] = true
		urls = append(urls, u)
	}
	return urls
}

// ---------------------------------------------------------------------------
// Agendador e execução
// ---------------------------------------------------------------------------

func (a *App) schedulerLoop() {
	for {
		a.mu.Lock()
		ready := a.tools.Ready
		maxConcurrent := a.settings.Concurrency
		var next *Job
		if ready && a.active < maxConcurrent {
			for _, job := range a.jobs {
				if job.State == "waiting" && !job.canceled {
					next = job
					break
				}
			}
			if next != nil {
				next.State = "running"
				next.Status = "Iniciando…"
				a.active++
			}
		}
		if !ready {
			// A espera aparece na linha do job, sem mistério.
			for _, job := range a.jobs {
				if job.State == "waiting" && !job.canceled {
					job.Status = "Baixando ferramentas (yt-dlp/ffmpeg/Deno)…"
				}
			}
		}
		a.mu.Unlock()

		if next != nil {
			go func(job *Job) {
				a.runJob(job)
				a.mu.Lock()
				a.active--
				a.mu.Unlock()
			}(next)
			continue
		}
		time.Sleep(300 * time.Millisecond)
	}
}

func (a *App) runJob(job *Job) {
	if err := os.MkdirAll(job.Options.OutDir, 0o755); err != nil {
		a.finishJob(job, "error", "Erro: não consegui criar a pasta de destino — "+err.Error())
		return
	}

	deno := ""
	if fileOK(a.denoPath()) {
		deno = a.denoPath()
	}
	args := buildArguments(job, a.toolsDir, deno)
	a.logLine(job, "CMD: "+a.ytDlpPath()+" "+strings.Join(args, " "))

	cmd := exec.Command(a.ytDlpPath(), args...)
	hideWindow(cmd)
	stdout, err := cmd.StdoutPipe()
	if err != nil {
		a.finishJob(job, "error", "Erro ao iniciar yt-dlp: "+err.Error())
		return
	}
	cmd.Stderr = cmd.Stdout

	a.mu.Lock()
	if job.canceled {
		a.mu.Unlock()
		a.finishJob(job, "canceled", "Cancelado")
		return
	}
	job.cmd = cmd
	a.mu.Unlock()

	if err := cmd.Start(); err != nil {
		a.finishJob(job, "error", "Erro ao iniciar yt-dlp: "+err.Error())
		return
	}

	lastError := ""
	scanner := bufio.NewScanner(stdout)
	scanner.Buffer(make([]byte, 0, 64*1024), 1024*1024)
	for scanner.Scan() {
		a.handleLine(job, strings.TrimSpace(scanner.Text()), &lastError)
	}
	waitErr := cmd.Wait()

	a.mu.Lock()
	wasCanceled := job.canceled
	job.cmd = nil
	a.mu.Unlock()

	switch {
	case wasCanceled:
		a.finishJob(job, "canceled", "Cancelado")
	case waitErr == nil:
		a.mu.Lock()
		job.Percent = "100%"
		job.PctValue = 100
		job.Speed = ""
		job.Eta = ""
		a.addHistoryLocked(HistoryEntry{
			URL: job.URL, Title: job.Title, Path: job.FilePath, When: time.Now().Unix(),
		})
		a.mu.Unlock()
		a.finishJob(job, "done", "Concluído ✔")
	default:
		message := "Erro"
		if lastError != "" {
			message = "Erro: " + friendlyError(lastError)
		}
		a.finishJob(job, "error", message)
	}
}

func (a *App) finishJob(job *Job, state, status string) {
	a.mu.Lock()
	job.State = state
	job.Status = status
	if state != "done" {
		job.Speed = ""
		job.Eta = ""
	}
	a.mu.Unlock()
}

func (a *App) cancelJob(job *Job) {
	a.mu.Lock()
	if job.State == "done" || job.State == "error" || job.State == "canceled" {
		a.mu.Unlock()
		return
	}
	job.canceled = true
	wasWaiting := job.State == "waiting"
	cmd := job.cmd
	a.mu.Unlock()

	if cmd != nil && cmd.Process != nil {
		killTree(cmd.Process.Pid)
	}
	if wasWaiting {
		a.finishJob(job, "canceled", "Cancelado")
	}
}

func killTree(pid int) {
	if runtime.GOOS == "windows" {
		_ = exec.Command("taskkill", "/PID", strconv.Itoa(pid), "/T", "/F").Run()
		return
	}
	if process, err := os.FindProcess(pid); err == nil {
		_ = process.Kill()
	}
}

// ---------------------------------------------------------------------------
// Leitura da saída do yt-dlp
// ---------------------------------------------------------------------------

func (a *App) handleLine(job *Job, line string, lastError *string) {
	if line == "" {
		return
	}
	a.logLine(job, line)

	if progress, ok := parseProgress(line); ok {
		a.mu.Lock()
		job.Percent = progress.Percent
		job.PctValue = progress.PctValue
		job.Speed = progress.Speed
		job.Eta = progress.Eta
		if progress.Title != "" {
			job.Title = progress.Title
		}
		if progress.IsLive {
			job.Status = "Baixando / gravando…"
		} else {
			job.Status = "Baixando"
		}
		a.mu.Unlock()
		return
	}

	a.mu.Lock()
	switch {
	case strings.HasPrefix(line, "[Merger]"), strings.HasPrefix(line, "[VideoRemuxer]"):
		job.Status = "Juntando áudio e vídeo…"
	case strings.HasPrefix(line, "[youtube]"), strings.HasPrefix(line, "[info]"):
		job.Status = "Buscando informações do vídeo…"
	case strings.HasPrefix(line, "[ExtractAudio]"):
		job.Status = "Convertendo áudio…"
	case strings.HasPrefix(line, "[EmbedThumbnail]"),
		strings.HasPrefix(line, "[Metadata]"),
		strings.HasPrefix(line, "[EmbedSubtitle]"):
		job.Status = "Finalizando arquivo…"
	case strings.HasPrefix(line, "ERROR:"):
		*lastError = line
	}
	if path := pathFromLine(line); path != "" {
		job.FilePath = path
	}
	a.mu.Unlock()
}

type progressUpdate struct {
	Percent  string
	PctValue float64
	Speed    string
	Eta      string
	Title    string
	IsLive   bool
}

// Interpreta uma linha "SNOW|pct|speed|eta|title". O yt-dlp imprime o
// template como "[download] download:SNOW|..." — os prefixos são tolerados.
func parseProgress(line string) (progressUpdate, bool) {
	normalized := line
	normalized = strings.TrimPrefix(normalized, "[download] ")
	normalized = strings.TrimPrefix(normalized, "download:")
	if !strings.HasPrefix(normalized, "SNOW|") {
		return progressUpdate{}, false
	}
	parts := strings.SplitN(normalized, "|", 5)
	if len(parts) < 5 {
		return progressUpdate{}, false
	}

	percent := cleanValue(parts[1])
	pctValue := -1.0
	if parsed, err := strconv.ParseFloat(strings.TrimSuffix(strings.TrimSpace(parts[1]), "%"), 64); err == nil {
		pctValue = parsed
	}
	title := strings.TrimSpace(parts[4])
	if strings.EqualFold(title, "NA") {
		title = ""
	}
	return progressUpdate{
		Percent:  percent,
		PctValue: pctValue,
		Speed:    cleanValue(parts[2]),
		Eta:      cleanValue(parts[3]),
		Title:    title,
		IsLive:   percent == "—",
	}, true
}

func cleanValue(value string) string {
	trimmed := strings.TrimSpace(value)
	lower := strings.ToLower(trimmed)
	if trimmed == "" || lower == "n/a" || lower == "na" || lower == "none" || strings.HasPrefix(lower, "unknown") {
		return "—"
	}
	return trimmed
}

// Acha o caminho do arquivo final numa linha de saída do yt-dlp.
func pathFromLine(line string) string {
	path := ""
	switch {
	case strings.HasPrefix(line, "[Merger] Merging formats into "):
		path = strings.Trim(strings.TrimSpace(line[len("[Merger] Merging formats into "):]), "\"")
	case strings.HasPrefix(line, "[ExtractAudio] Destination: "):
		path = line[len("[ExtractAudio] Destination: "):]
	case strings.HasPrefix(line, "[VideoRemuxer] ") && strings.Contains(line, "Destination: "):
		path = line[strings.Index(line, "Destination: ")+len("Destination: "):]
	case strings.HasPrefix(line, "[download] Destination: "):
		path = line[len("[download] Destination: "):]
	case strings.HasPrefix(line, "[download] ") && strings.HasSuffix(line, " has already been downloaded"):
		path = strings.TrimSuffix(line[len("[download] "):], " has already been downloaded")
	}
	path = strings.TrimSpace(path)
	switch strings.ToLower(filepath.Ext(path)) {
	case "", ".vtt", ".srt", ".ass", ".lrc", ".json", ".jpg", ".jpeg", ".png", ".webp", ".part", ".ytdl":
		return ""
	}
	return path
}

// Traduz os erros mais comuns do yt-dlp.
func friendlyError(message string) string {
	lower := strings.ToLower(message)
	switch {
	case strings.Contains(lower, "sign in to confirm"), strings.Contains(lower, "not a bot"):
		return "YouTube pediu login — confira os cookies do Firefox"
	case strings.Contains(lower, "login required"), strings.Contains(lower, "rate-limit"),
		strings.Contains(lower, "requires authentication"), strings.Contains(lower, "private"):
		return "Precisa de login — confira os cookies do navegador"
	case strings.Contains(lower, "requested format is not available"):
		return "Qualidade indisponível — tente \"Melhor qualidade\""
	case strings.Contains(lower, "unsupported url"):
		return "Link não suportado"
	case strings.Contains(lower, "video unavailable"), strings.Contains(lower, "has been removed"):
		return "Vídeo indisponível"
	case strings.Contains(lower, "drm"):
		return "Conteúdo com DRM — não dá para baixar"
	case strings.Contains(lower, "could not copy") && strings.Contains(lower, "cookie"):
		return "Não consegui ler os cookies — feche o navegador e tente de novo"
	}
	msg := strings.TrimSpace(strings.TrimPrefix(message, "ERROR:"))
	if len(msg) > 120 {
		msg = msg[:120] + "…"
	}
	return msg
}

// ---------------------------------------------------------------------------
// Log da saída do yt-dlp (para descobrir por que um download trava)
// ---------------------------------------------------------------------------

var logMu sync.Mutex

func (a *App) logLine(job *Job, line string) {
	logMu.Lock()
	defer logMu.Unlock()
	path := filepath.Join(a.dataDir, "yt-dlp.log")
	if info, err := os.Stat(path); err == nil && info.Size() > 2*1024*1024 {
		_ = os.Remove(path)
	}
	file, err := os.OpenFile(path, os.O_APPEND|os.O_CREATE|os.O_WRONLY, 0o644)
	if err != nil {
		return
	}
	defer file.Close()
	fmt.Fprintf(file, "[%s] #%d %s\n", time.Now().Format("15:04:05"), job.ID, line)
}
