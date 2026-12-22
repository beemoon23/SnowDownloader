# SnowDownloader — página pessoal

Página pessoal para baixar vídeos em até 4K, rodando na própria máquina.
Recomeço do zero (2026-12-22), depois que o app desktop foi apagado.

## Como funciona

Um programinha único (Go, sem instalação) sobe um servidor local e abre a
página no navegador. Cola o link, escolhe a qualidade e baixa — o download
acontece na tua máquina, com a tua internet e os cookies do teu navegador.

- Qualidade padrão: melhor disponível (até 4K), vídeo + áudio juntos no MP4
- Cookies do Firefox por padrão (evita o limite de velocidade do YouTube)
- Fila com progresso, velocidade e tempo restante ao vivo
- Colar só preenche o campo; baixar é no botão (ou "Colar e baixar")

## Lições do app antigo, já aplicadas

- **Deno desde o primeiro dia**: o yt-dlp precisa de um runtime JS para
  extrair o YouTube direito; sem ele, formatos somem e o download arrasta.
- **Ferramentas num lugar fixo** (`%LOCALAPPDATA%\SnowDownloader\tools`):
  yt-dlp, ffmpeg e Deno baixam uma vez só, com progresso na página.
- **Fragmentos em paralelo** (`--concurrent-fragments 4`) e
  **detecção de throttling** (`--throttled-rate 100K`).
- **yt-dlp se atualiza sozinho** no máximo 1x por semana.
- **Log da saída** em `%LOCALAPPDATA%\SnowDownloader\yt-dlp.log`, para
  diagnosticar qualquer travamento sem chute.
- A página escuta **só em localhost** — é pessoal, não é um site.

## Rodar

```bash
go build -o SnowDownloader.exe .   # Windows
./SnowDownloader.exe               # abre a página no navegador
```

Opções: `-port 8765` (porta local), `-no-open` (não abrir o navegador).

## Testes

```bash
go test ./...
```
