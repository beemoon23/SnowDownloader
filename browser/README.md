# SnowDownloader Browser Companion

Extensão híbrida para Firefox e Chrome. Nesta fase, o objetivo é testar a extensão sem instalar o aplicativo ou o Native Messaging Host. Downloads diretos compatíveis funcionam apenas com o navegador; a ação de enviar ao desktop aparece desativada quando o host não está instalado.

## Gerar pacotes no macOS ou Linux
Abra o Terminal na raiz do repositório e execute:

```bash
bash browser/build.sh
```

Isso cria os diretórios e arquivos ZIP em `browser/dist`.

## Instalar para teste no macOS

### Chrome
1. Abra `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação**.
4. Selecione `browser/dist/chrome`.

### Firefox
1. Abra `about:debugging#/runtime/this-firefox`.
2. Clique em **Carregar extensão temporária…**.
3. Selecione `browser/dist/firefox/manifest.json`.

No Firefox, a extensão temporária pode ser removida ao fechar o navegador; carregue-a novamente para continuar testando. No Chrome, a extensão descompactada permanece instalada no perfil, embora possa precisar ser recarregada após alterações.

## O que testar sem o desktop
- Abrir uma URL direta de arquivo com extensão reconhecida (por exemplo, PDF, ZIP, MP4 ou MP3) e verificar se o botão de download fica disponível.
- Iniciar o download e confirmar o comportamento do diálogo/local de salvamento do navegador.
- Abrir páginas comuns e verificar se o botão de download direto fica desativado.
- Confirmar que o botão de encaminhamento ao Desktop aparece desativado com a indicação de que o host não está conectado.

## Integração desktop (fase posterior)
No Windows, o build gera `SnowDownloaderBridge.exe`. O manifesto Native Messaging deve apontar para ele, não para o SnowDownloader.exe. O bridge valida mensagens `enqueue` e URLs HTTP/HTTPS e inicia o `SnowDownloader.exe` que estiver na mesma pasta com `--enqueue-url <url>`.

O registro do host usa `allowed_origins` para Chrome e `allowed_extensions` para Firefox. Para configurar no Windows, obtenha o ID da extensão Chrome em `chrome://extensions` e execute:

```powershell
.\browser\install-native-host.ps1 -BridgePath "C:\caminho\SnowDownloaderBridge.exe" -ChromeExtensionId "SEU_ID_DE_32_CARACTERES"
```

## Limitações desta fase
O download direto reconhece extensões explícitas no caminho da URL; não detecta streams embutidos, não acessa conteúdo protegido por DRM e não garante compatibilidade com páginas que exigem autenticação/cookies. A detecção avançada e a fila integrada serão evoluções futuras.
