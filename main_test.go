package main

import (
	"strings"
	"testing"
)

func testJob(quality, cookies int) *Job {
	return &Job{
		URL:     "https://www.youtube.com/watch?v=abc",
		Options: JobOptions{OutDir: `C:\Videos`, Quality: quality, Cookies: cookies},
	}
}

func contains(args []string, want string) bool {
	for _, arg := range args {
		if arg == want {
			return true
		}
	}
	return false
}

func TestDefaultQualityKeeps4KAndDeno(t *testing.T) {
	args := buildArguments(testJob(0, 1), `C:\tools`, `C:\tools\deno.exe`)
	for _, want := range []string{
		"bv*+ba/b", "res,vcodec:h264,acodec:m4a", "--merge-output-format", "mp4",
		"--concurrent-fragments", "4", "--throttled-rate", "100K",
		"--js-runtimes", `deno:C:\tools\deno.exe`,
		"--cookies-from-browser", "firefox",
	} {
		if !contains(args, want) {
			t.Errorf("argumentos sem %q: %v", want, args)
		}
	}
}

func TestQuality2160LimitsHeight(t *testing.T) {
	args := buildArguments(testJob(1, 0), `C:\tools`, "")
	if !contains(args, "bv*[height<=2160]+ba/b[height<=2160]") {
		t.Errorf("formato 4K não encontrado: %v", args)
	}
	if contains(args, "--cookies-from-browser") {
		t.Errorf("cookies não deviam entrar com índice 0: %v", args)
	}
	if contains(args, "--js-runtimes") {
		t.Errorf("sem Deno não devia passar --js-runtimes: %v", args)
	}
}

func TestAudioOnly(t *testing.T) {
	args := buildArguments(testJob(6, 0), `C:\tools`, "")
	if !contains(args, "-x") || !contains(args, "mp3") {
		t.Errorf("áudio MP3 mal montado: %v", args)
	}
	if contains(args, "-f") {
		t.Errorf("só áudio não devia ter -f: %v", args)
	}
}

func TestParseProgress(t *testing.T) {
	progress, ok := parseProgress("[download] download:SNOW| 42.5%|  3.25MiB/s|00:31|Meu Vídeo")
	if !ok {
		t.Fatal("linha de progresso não reconhecida")
	}
	if progress.PctValue != 42.5 || progress.Speed != "3.25MiB/s" || progress.Title != "Meu Vídeo" {
		t.Errorf("progresso errado: %+v", progress)
	}

	live, ok := parseProgress("download:SNOW|NA|NA|NA|Live agora")
	if !ok || !live.IsLive || live.Percent != "—" {
		t.Errorf("live mal interpretada: %+v ok=%v", live, ok)
	}

	if _, ok := parseProgress("[youtube] Extracting URL: https://…"); ok {
		t.Error("linha que não é progresso foi aceita")
	}
}

func TestExtractURLs(t *testing.T) {
	urls := extractURLs("olha https://a.com/v=1 e https://b.com/x. de novo https://a.com/v=1")
	if len(urls) != 2 || urls[0] != "https://a.com/v=1" || urls[1] != "https://b.com/x" {
		t.Errorf("URLs erradas: %v", urls)
	}
	if got := extractURLs("sem link nenhum"); len(got) != 0 {
		t.Errorf("esperava vazio, veio %v", got)
	}
}

func TestFriendlyError(t *testing.T) {
	msg := friendlyError("ERROR: Sign in to confirm you're not a bot")
	if !strings.Contains(msg, "login") {
		t.Errorf("erro não traduzido: %q", msg)
	}
}
