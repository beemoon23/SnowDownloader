# SnowDownloader Browser Companion

Extensão híbrida para Firefox e Chrome. URLs diretas de arquivos conhecidos são baixadas pela API do navegador. Outras páginas HTTP(S) podem ser encaminhadas ao SnowDownloader Desktop via Native Messaging.

## Gerar extensões
Execute `powershell -ExecutionPolicy Bypass -File .\browser\build.ps1` na raiz do repositório.
- Firefox: `about:debugging#/runtime/this-firefox` > Carregar extensão temporária > `browser/dist/firefox`.
- Chrome: `chrome://extensions` > Modo do desenvolvedor > Carregar sem compactação > `browser/dist/chrome`.

## Host nativo
O build gera `SnowDownloaderBridge.exe`, um executável auxiliar separado. O manifesto Native Messaging deve apontar para ele, não para o SnowDownloader.exe. O bridge valida mensagens `enqueue` e URLs HTTP/HTTPS e inicia o `SnowDownloader.exe` que estiver na mesma pasta com `--enqueue-url <url>`.

O registro do host no Windows usa um manifesto com `allowed_origins` para Chrome e `allowed_extensions` para Firefox. Para configurar, obtenha o ID da extensão Chrome em `chrome://extensions` e execute:

```powershell
.\browser\install-native-host.ps1 -BridgePath "C:\caminho\SnowDownloaderBridge.exe" -ChromeExtensionId "SEU_ID_DE_32_CARACTERES"
```

## Escopo desta primeira base
O download direto reconhece extensões de arquivo explícitas. Não detecta streams embutidos, não contorna DRM e não reporta progresso da fila do desktop à extensão. O envio ao desktop inicia o aplicativo com o link recebido; integração com instância já aberta e retorno de progresso serão evoluções posteriores.
