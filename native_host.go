package main

import (
 "encoding/binary"
 "encoding/json"
 "fmt"
 "io"
 "net/url"
 "os"
 "os/exec"
)
const maxNativeMessage = 1 << 20
type nativeRequest struct { Type string `json:"type"`; URL string `json:"url"` }
type nativeResponse struct { OK bool `json:"ok"`; Error string `json:"error,omitempty"` }

func runNativeHost() error {
 for {
  var size uint32
  if err := binary.Read(os.Stdin, binary.LittleEndian, &size); err != nil {
   if err == io.EOF { return nil }; return err
  }
  if size == 0 || size > maxNativeMessage {
   _ = writeNativeResponse(nativeResponse{Error:"Tamanho de mensagem inválido."})
   if size > maxNativeMessage { return fmt.Errorf("mensagem Native Messaging excede o limite") }; continue
  }
  payload := make([]byte, size)
  if _, err := io.ReadFull(os.Stdin, payload); err != nil { return err }
  var req nativeRequest
  if err := json.Unmarshal(payload, &req); err != nil { _ = writeNativeResponse(nativeResponse{Error:"JSON inválido."}); continue }
  parsed, err := url.ParseRequestURI(req.URL)
  if req.Type != "enqueue" || err != nil || (parsed.Scheme != "http" && parsed.Scheme != "https") || parsed.Host == "" || len(req.URL) > 8192 {
   _ = writeNativeResponse(nativeResponse{Error:"Comando ou URL HTTP/HTTPS inválida."}); continue
  }
  exe, err := os.Executable()
  if err != nil { _ = writeNativeResponse(nativeResponse{Error:"Não foi possível localizar o aplicativo."}); continue }
  cmd := exec.Command(exe, "--enqueue-url", req.URL)
  if err := cmd.Start(); err != nil { _ = writeNativeResponse(nativeResponse{Error:"Não foi possível iniciar o SnowDownloader Desktop."}); continue }
  if err := writeNativeResponse(nativeResponse{OK:true}); err != nil { return err }
 }
}
func writeNativeResponse(v nativeResponse) error {
 b, err := json.Marshal(v); if err != nil { return err }
 if err := binary.Write(os.Stdout, binary.LittleEndian, uint32(len(b))); err != nil { return err }
 _, err = os.Stdout.Write(b); return err
}
