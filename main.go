// SnowDownloader (página pessoal) — servidor local que serve a página de
// downloads e roda o yt-dlp na própria máquina. Feito do zero em 2026-12-22,
// com as lições do app antigo: Deno desde o primeiro dia (o yt-dlp precisa
// de um runtime JS pra extrair o YouTube direito), ferramentas num lugar
// fixo, fragmentos em paralelo, cookies do Firefox e log da saída.
package main

import (
	"archive/zip"
	_ "embed"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"log"
	"net"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"sync"
	"time"
)

//go:embed page.html
var pageHTML []byte

// ---------------------------------------------------------------------------
// Configurações e histórico (JSON na pasta de dados do app)
// ---------------------------------------------------------------------------

type Settings struct {
	OutDir         string `json:"outDir"`
	Quality        int    `json:"quality"`
	Cookies        int    `json:"cookies"`
	Concurrency    int    `json:"concurrency"`
	LastYtDlpCheck int64  `json:"lastYtDlpCheck"`
}

type HistoryEntry struct {
	URL   string `json:"url"`
	Title string `json:"title"`
	Path  string `json:"path"`
	When  int64  `json:"when"`
}

type App struct {
	mu       sync.Mutex
	dataDir  string
	toolsDir string
	settings Settings
	history  []HistoryEntry
	tools    ToolsState
	jobs     []*Job
	nextID   int
	active   int
	status   string
}

func appDataDir() string {
	if cache, err := os.UserCacheDir(); err == nil && cache != "" {
		return filepath.Join(cache, "SnowDownloader")
	}
	home, _ := os.UserHomeDir()
	return filepath.Join(home, ".snowdownloader")
}

func defaultOutDir() string {
	home, _ := os.UserHomeDir()
	videos := filepath.Join(home, "Videos")
	if info, err := os.Stat(videos); err == nil && info.IsDir() {
		return videos
	}
	return home
}

func (a *App) loadSettings() {
	a.settings = Settings{
		OutDir:      defaultOutDir(),
		Quality:     0, // Melhor qualidade disponível (até 4K)
		Cookies:     1, // Firefox (navegador do Gui; evita o limite do YouTube)
		Concurrency: 2,
	}
	data, err := os.ReadFile(filepath.Join(a.dataDir, "settings.json"))
	if err == nil {
		_ = json.Unmarshal(data, &a.settings)
	}
	if a.settings.OutDir == "" {
		a.settings.OutDir = defaultOutDir()
	}
	if a.settings.Concurrency < 1 || a.settings.Concurrency > 4 {
		a.settings.Concurrency = 2
	}
}

func (a *App) saveSettingsLocked() {
	data, _ := json.MarshalIndent(a.settings, "", "  ")
	_ = os.WriteFile(filepath.Join(a.dataDir, "settings.json"), data, 0o644)
}

func (a *App) loadHistory() {
	data, err := os.ReadFile(filepath.Join(a.dataDir, "history.json"))
	if err == nil {
		_ = json.Unmarshal(data, &a.history)
	}
}

func (a *App) addHistoryLocked(entry HistoryEntry) {
	a.history = append(a.history, entry)
	if len(a.history) > 500 {
		a.history = a.history[len(a.history)-500:]
	}
	data, _ := json.MarshalIndent(a.history, "", "  ")
	_ = os.WriteFile(filepath.Join(a.dataDir, "history.json"), data, 0o644)
}

func (a *App) setStatus(text string) {
	a.mu.Lock()
	a.status = text
	a.mu.Unlock()
}

// ---------------------------------------------------------------------------
// Ferramentas: yt-dlp + ffmpeg + Deno, baixados uma vez para um lugar fixo
// ---------------------------------------------------------------------------

type ToolsState struct {
	Ready   bool    `json:"ready"`
	Phase   string  `json:"phase"`
	Percent float64 `json:"percent"`
	Error   string  `json:"error"`
}

func exeName(name string) string {
	if runtime.GOOS == "windows" {
		return name + ".exe"
	}
	return name
}

func (a *App) ytDlpPath() string   { return filepath.Join(a.toolsDir, exeName("yt-dlp")) }
func (a *App) ffmpegPath() string  { return filepath.Join(a.toolsDir, exeName("ffmpeg")) }
func (a *App) ffprobePath() string { return filepath.Join(a.toolsDir, exeName("ffprobe")) }
func (a *App) denoPath() string    { return filepath.Join(a.toolsDir, exeName("deno")) }

func fileOK(path string) bool {
	info, err := os.Stat(path)
	return err == nil && !info.IsDir() && info.Size() > 0
}

func (a *App) toolsReady() bool {
	return fileOK(a.ytDlpPath()) && fileOK(a.ffmpegPath()) &&
		fileOK(a.ffprobePath()) && fileOK(a.denoPath())
}

func (a *App) setToolsPhase(phase string, percent float64) {
	a.mu.Lock()
	a.tools.Phase = phase
	a.tools.Percent = percent
	a.mu.Unlock()
}

type toolDownload struct {
	name     string // nome amigável
	url      string
	zip      bool     // true se o download é um .zip
	wanted   []string // arquivos a extrair do zip (nome base)
	destFile string   // destino quando não é zip
}

func toolDownloads(toolsDir string) []toolDownload {
	ytDlp := "yt-dlp"
	switch runtime.GOOS {
	case "windows":
		ytDlp = "yt-dlp.exe"
	case "darwin":
		ytDlp = "yt-dlp_macos"
	}
	downloads := []toolDownload{
		{
			name:     "yt-dlp",
			url:      "https://github.com/yt-dlp/yt-dlp/releases/latest/download/" + ytDlp,
			destFile: filepath.Join(toolsDir, exeName("yt-dlp")),
		},
	}

	// Deno: runtime JS que o yt-dlp usa para extrair o YouTube.
	denoZip := map[string]string{
		"windows": "deno-x86_64-pc-windows-msvc.zip",
		"linux":   "deno-x86_64-unknown-linux-gnu.zip",
		"darwin":  "deno-aarch64-apple-darwin.zip",
	}[runtime.GOOS]
	if denoZip != "" {
		downloads = append(downloads, toolDownload{
			name:   "Deno",
			url:    "https://github.com/denoland/deno/releases/latest/download/" + denoZip,
			zip:    true,
			wanted: []string{exeName("deno")},
		})
	}

	// ffmpeg: necessário para juntar vídeo + áudio (4K).
	if runtime.GOOS == "windows" {
		downloads = append(downloads, toolDownload{
			name:   "ffmpeg",
			url:    "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip",
			zip:    true,
			wanted: []string{"ffmpeg.exe", "ffprobe.exe"},
		})
	}
	return downloads
}

func (a *App) ensureTools() {
	if err := os.MkdirAll(a.toolsDir, 0o755); err != nil {
		a.mu.Lock()
		a.tools.Error = "Não consegui criar a pasta de ferramentas: " + err.Error()
		a.mu.Unlock()
		return
	}

	for _, tool := range toolDownloads(a.toolsDir) {
		present := false
		if tool.zip {
			present = true
			for _, name := range tool.wanted {
				if !fileOK(filepath.Join(a.toolsDir, name)) {
					present = false
				}
			}
		} else {
			present = fileOK(tool.destFile)
		}
		if present {
			continue
		}

		a.setToolsPhase("Baixando "+tool.name+" (só na primeira vez)…", 0)
		err := a.downloadTool(tool)
		if err != nil {
			a.mu.Lock()
			a.tools.Error = "Falha ao baixar " + tool.name + ": " + err.Error()
			a.tools.Phase = ""
			a.mu.Unlock()
			return
		}
	}

	if runtime.GOOS != "windows" {
		// Fora do Windows, usa o ffmpeg/ffprobe do sistema via link
		// simbólico na pasta de ferramentas. Sem o ffprobe, a etapa de
		// embutir miniatura/metadados falha no fim do download.
		for _, name := range []string{"ffmpeg", "ffprobe"} {
			dest := filepath.Join(a.toolsDir, name)
			if !fileOK(dest) {
				if path, err := exec.LookPath(name); err == nil {
					_ = os.Symlink(path, dest)
				}
			}
		}
	}

	a.mu.Lock()
	a.tools.Ready = a.toolsReady()
	a.tools.Phase = ""
	a.tools.Percent = 100
	ready := a.tools.Ready
	a.mu.Unlock()
	if ready {
		a.setStatus("Pronto. Cola o link e baixa em 4K.")
		go a.maybeUpdateYtDlp()
	} else {
		a.mu.Lock()
		a.tools.Error = "Ferramentas incompletas (yt-dlp/ffmpeg/Deno). Verifique a internet e reabra o programa."
		a.mu.Unlock()
	}
}

func (a *App) downloadTool(tool toolDownload) error {
	resp, err := http.Get(tool.url)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return fmt.Errorf("HTTP %d", resp.StatusCode)
	}

	dest := tool.destFile
	if tool.zip {
		dest = filepath.Join(a.toolsDir, tool.name+".zip")
	}
	tmp := dest + ".part"
	out, err := os.Create(tmp)
	if err != nil {
		return err
	}

	total := resp.ContentLength
	buf := make([]byte, 128*1024)
	var done int64
	for {
		n, readErr := resp.Body.Read(buf)
		if n > 0 {
			if _, err := out.Write(buf[:n]); err != nil {
				out.Close()
				return err
			}
			done += int64(n)
			if total > 0 {
				a.setToolsPhase(
					fmt.Sprintf("Baixando %s… %.0f / %.0f MB", tool.name, float64(done)/1048576, float64(total)/1048576),
					float64(done)*100/float64(total))
			}
		}
		if readErr == io.EOF {
			break
		}
		if readErr != nil {
			out.Close()
			return readErr
		}
	}
	if err := out.Close(); err != nil {
		return err
	}
	_ = os.Remove(dest)
	if err := os.Rename(tmp, dest); err != nil {
		return err
	}

	if tool.zip {
		a.setToolsPhase("Extraindo "+tool.name+"…", 100)
		if err := extractFromZip(dest, a.toolsDir, tool.wanted); err != nil {
			return err
		}
		_ = os.Remove(dest)
	} else if runtime.GOOS != "windows" {
		_ = os.Chmod(dest, 0o755)
	}
	return nil
}

func extractFromZip(zipPath, destDir string, wanted []string) error {
	reader, err := zip.OpenReader(zipPath)
	if err != nil {
		return err
	}
	defer reader.Close()

	want := map[string]bool{}
	for _, name := range wanted {
		want[strings.ToLower(name)] = true
	}
	found := 0
	for _, file := range reader.File {
		base := filepath.Base(file.Name)
		if !want[strings.ToLower(base)] {
			continue
		}
		rc, err := file.Open()
		if err != nil {
			return err
		}
		dest := filepath.Join(destDir, strings.ToLower(base))
		out, err := os.Create(dest)
		if err != nil {
			rc.Close()
			return err
		}
		_, copyErr := io.Copy(out, rc)
		rc.Close()
		out.Close()
		if copyErr != nil {
			return copyErr
		}
		if runtime.GOOS != "windows" {
			_ = os.Chmod(dest, 0o755)
		}
		found++
	}
	if found < len(wanted) {
		return fmt.Errorf("arquivos não encontrados dentro do zip")
	}
	return nil
}

// Atualiza o yt-dlp no máximo 1x por semana, em segundo plano.
func (a *App) maybeUpdateYtDlp() {
	a.mu.Lock()
	last := a.settings.LastYtDlpCheck
	a.mu.Unlock()
	if time.Now().Unix()-last < 7*24*3600 {
		return
	}
	cmd := exec.Command(a.ytDlpPath(), "-U")
	hideWindow(cmd)
	if err := cmd.Run(); err == nil {
		a.mu.Lock()
		a.settings.LastYtDlpCheck = time.Now().Unix()
		a.saveSettingsLocked()
		a.mu.Unlock()
	}
}

// ---------------------------------------------------------------------------
// HTTP: página + API
// ---------------------------------------------------------------------------

type stateResponse struct {
	Tools     ToolsState `json:"tools"`
	Settings  Settings   `json:"settings"`
	Qualities []string   `json:"qualities"`
	Cookies   []string   `json:"cookies"`
	Jobs      []JobView  `json:"jobs"`
	Status    string     `json:"status"`
	History   int        `json:"history"`
}

func (a *App) handleState(w http.ResponseWriter, r *http.Request) {
	a.mu.Lock()
	jobs := make([]JobView, 0, len(a.jobs))
	for _, job := range a.jobs {
		jobs = append(jobs, job.view())
	}
	resp := stateResponse{
		Tools:     a.tools,
		Settings:  a.settings,
		Qualities: qualityNames(),
		Cookies:   cookieNames(),
		Jobs:      jobs,
		Status:    a.status,
		History:   len(a.history),
	}
	a.mu.Unlock()
	writeJSON(w, resp)
}

type downloadRequest struct {
	Text        string `json:"text"`
	OutDir      string `json:"outDir"`
	Quality     int    `json:"quality"`
	Cookies     int    `json:"cookies"`
	Concurrency int    `json:"concurrency"`
}

func (a *App) handleDownload(w http.ResponseWriter, r *http.Request) {
	var req downloadRequest
	if err := json.NewDecoder(r.Body).Decode(&req); err != nil {
		http.Error(w, "pedido inválido", http.StatusBadRequest)
		return
	}
	urls := extractURLs(req.Text)
	if len(urls) == 0 {
		writeJSON(w, map[string]any{"ok": false, "message": "Cole pelo menos um link (começando com http:// ou https://)."})
		return
	}

	a.mu.Lock()
	if strings.TrimSpace(req.OutDir) != "" {
		a.settings.OutDir = strings.TrimSpace(req.OutDir)
	}
	a.settings.Quality = req.Quality
	a.settings.Cookies = req.Cookies
	if req.Concurrency >= 1 && req.Concurrency <= 4 {
		a.settings.Concurrency = req.Concurrency
	}
	a.saveSettingsLocked()
	opts := JobOptions{
		OutDir:  a.settings.OutDir,
		Quality: a.settings.Quality,
		Cookies: a.settings.Cookies,
	}

	added, skipped := 0, 0
	for _, url := range urls {
		if a.urlActiveLocked(url) {
			skipped++
			continue
		}
		a.nextID++
		a.jobs = append(a.jobs, &Job{
			ID:      a.nextID,
			URL:     url,
			Status:  "Na fila",
			State:   "waiting",
			Options: opts,
		})
		added++
	}
	a.status = fmt.Sprintf("%d link(s) na fila — baixando…", added)
	if skipped > 0 {
		a.status += fmt.Sprintf(" (%d repetido(s) ignorado(s))", skipped)
	}
	a.mu.Unlock()

	writeJSON(w, map[string]any{"ok": true, "added": added, "skipped": skipped})
}

func (a *App) urlActiveLocked(url string) bool {
	for _, job := range a.jobs {
		if job.URL == url && (job.State == "waiting" || job.State == "running") {
			return true
		}
	}
	return false
}

func (a *App) handleJobAction(w http.ResponseWriter, r *http.Request) {
	// /api/job/{id}/{action}
	parts := strings.Split(strings.Trim(r.URL.Path, "/"), "/")
	if len(parts) != 4 {
		http.NotFound(w, r)
		return
	}
	id, err := strconv.Atoi(parts[2])
	if err != nil {
		http.NotFound(w, r)
		return
	}
	action := parts[3]

	a.mu.Lock()
	var target *Job
	for _, job := range a.jobs {
		if job.ID == id {
			target = job
		}
	}
	a.mu.Unlock()
	if target == nil {
		http.NotFound(w, r)
		return
	}

	switch action {
	case "cancel":
		a.cancelJob(target)
	case "retry":
		a.mu.Lock()
		if target.State == "error" || target.State == "canceled" {
			target.State = "waiting"
			target.Status = "Na fila"
			target.Percent = ""
			target.PctValue = 0
			target.Speed = ""
			target.Eta = ""
			target.canceled = false
		}
		a.mu.Unlock()
	case "open-folder":
		openFolder(target.Options.OutDir)
	default:
		http.NotFound(w, r)
		return
	}
	writeJSON(w, map[string]any{"ok": true})
}

func (a *App) handleClearDone(w http.ResponseWriter, r *http.Request) {
	a.mu.Lock()
	kept := a.jobs[:0]
	for _, job := range a.jobs {
		if job.State == "waiting" || job.State == "running" {
			kept = append(kept, job)
		}
	}
	a.jobs = kept
	a.mu.Unlock()
	writeJSON(w, map[string]any{"ok": true})
}

func writeJSON(w http.ResponseWriter, value any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	_ = json.NewEncoder(w).Encode(value)
}

func openFolder(dir string) {
	if strings.TrimSpace(dir) == "" {
		return
	}
	_ = os.MkdirAll(dir, 0o755)
	var cmd *exec.Cmd
	switch runtime.GOOS {
	case "windows":
		cmd = exec.Command("explorer", dir)
	case "darwin":
		cmd = exec.Command("open", dir)
	default:
		cmd = exec.Command("xdg-open", dir)
	}
	_ = cmd.Start()
}

func openBrowser(url string) {
	var cmd *exec.Cmd
	switch runtime.GOOS {
	case "windows":
		cmd = exec.Command("rundll32", "url.dll,FileProtocolHandler", url)
	case "darwin":
		cmd = exec.Command("open", url)
	default:
		cmd = exec.Command("xdg-open", url)
	}
	_ = cmd.Start()
}

func main() {
	port := flag.Int("port", 8765, "porta da página local")
	noOpen := flag.Bool("no-open", false, "não abrir o navegador automaticamente")
	flag.Parse()

	app := &App{dataDir: appDataDir()}
	app.toolsDir = filepath.Join(app.dataDir, "tools")
	if err := os.MkdirAll(app.dataDir, 0o755); err != nil {
		log.Fatalf("pasta de dados: %v", err)
	}
	app.loadSettings()
	app.loadHistory()
	app.status = "Preparando ferramentas…"

	mux := http.NewServeMux()
	mux.HandleFunc("/", func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/" {
			http.NotFound(w, r)
			return
		}
		w.Header().Set("Content-Type", "text/html; charset=utf-8")
		_, _ = w.Write(pageHTML)
	})
	mux.HandleFunc("/api/state", app.handleState)
	mux.HandleFunc("/api/download", app.handleDownload)
	mux.HandleFunc("/api/job/", app.handleJobAction)
	mux.HandleFunc("/api/clear-done", app.handleClearDone)

	// Só localhost: é uma página pessoal, não um site.
	var listener net.Listener
	var err error
	for p := *port; p < *port+20; p++ {
		listener, err = net.Listen("tcp", fmt.Sprintf("127.0.0.1:%d", p))
		if err == nil {
			*port = p
			break
		}
	}
	if listener == nil {
		log.Fatalf("não consegui abrir uma porta local: %v", err)
	}

	go app.ensureTools()
	go app.schedulerLoop()

	url := fmt.Sprintf("http://127.0.0.1:%d/", *port)
	fmt.Printf("SnowDownloader rodando em %s (Ctrl+C para fechar)\n", url)
	if !*noOpen {
		openBrowser(url)
	}
	log.Fatal(http.Serve(listener, mux))
}
