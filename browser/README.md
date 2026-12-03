# SnowDownloader Browser Companion

Extensão híbrida para Firefox e Chrome. URLs diretas de arquivos conhecidos são baixadas pela API do navegador. Outras páginas HTTP(S) podem ser encaminhadas ao SnowDownloader Desktop via Native Messaging.

## Gerar extensões
Execute `powershell -ExecutionPolicy Bypass -File .\browser\build.ps1` na raiz do repositório.
- Firefox: `about:debugging#/runtime/this-firefox` > Carregar extensão temporária > `browser/dist/firefox`.
- Chrome: `chrome://extensions` > Modo do desenvolvedor > Carregar sem compactação > `browser/dist/chrome`.

## Host nativo
O mesmo executável atende o protocolo quando iniciado com `--native-host`. O host aceita somente mensagens `enqueue` com URL HTTP/HTTPS, limite de 8 KiB para URL e 1 MiB por mensagem. Para registrar no Windows, o manifesto Native Messaging deve apontar para o executável e listar o ID da extensão nas origens permitidas. O ID do Chrome depende do pacote instalado; o ID Gecko está declarado no manifesto Firefox.

## Escopo desta primeira base
O download direto reconhece extensões de arquivo explícitas. Não detecta streams embutidos, não contorna DRM e não reporta progresso da fila do desktop à extensão. O envio ao desktop abre uma instância do aplicativo com o link recebido; integração com instância existente e instalador automático do host ficam para o próximo ciclo.
