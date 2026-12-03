package main

import (
 "encoding/binary"
 "encoding/json"
 "fmt"
 "io"
 "net/url"
 "os"
 "os/exec"
 "path/filepath"
)

const maxNativeMessage = 1 << 20
type request struct { Type string `json:"type"`; URL string `json:"url"` }
type response struct { OK bool `json:"ok"`; Error string `json:"error,omitempty"` }

func main() {
 if err:=serve(); err!=nil { os.Exit(1) }
}
func serve() error {
 for {
  var size uint32
  if err:=binary.Read(os.Stdin,binary.LittleEndian,&size); err!=nil { if err==io.EOF{return nil};return err }
  if size==0 || size>maxNativeMessage { _=write(response{Error:"Tamanho de mensagem inválido."}); if size>maxNativeMessage{return fmt.Errorf("mensagem excede limite")};continue }
  payload:=make([]byte,size); if _,err:=io.ReadFull(os.Stdin,payload);err!=nil{return err}
  var req request
  if err:=json.Unmarshal(payload,&req);err!=nil{_=write(response{Error:"JSON inválido."});continue}
  parsed,err:=url.ParseRequestURI(req.URL)
  if req.Type!="enqueue" || err!=nil || (parsed.Scheme!="http"&&parsed.Scheme!="https") || parsed.Host=="" || len(req.URL)>8192 { _=write(response{Error:"Comando ou URL HTTP/HTTPS inválida."});continue }
  self,err:=os.Executable();if err!=nil{_=write(response{Error:"Não foi possível localizar o bridge."});continue}
  app:=filepath.Join(filepath.Dir(self),"SnowDownloader.exe")
  if _,err:=os.Stat(app);err!=nil{_=write(response{Error:"SnowDownloader.exe não encontrado ao lado do bridge."});continue}
  cmd:=exec.Command(app,"--enqueue-url",req.URL)
  if err:=cmd.Start();err!=nil{_=write(response{Error:"Não foi possível iniciar o SnowDownloader Desktop."});continue}
  if err:=write(response{OK:true});err!=nil{return err}
 }
}
func write(v response)error{
 b,err:=json.Marshal(v);if err!=nil{return err}
 if err:=binary.Write(os.Stdout,binary.LittleEndian,uint32(len(b)));err!=nil{return err}
 _,err=os.Stdout.Write(b);return err
}
