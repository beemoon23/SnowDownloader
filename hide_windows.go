//go:build windows

package main

import (
	"os/exec"
	"syscall"
)

// Esconde a janela de console do yt-dlp/ffmpeg no Windows.
func hideWindow(cmd *exec.Cmd) {
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true}
}
