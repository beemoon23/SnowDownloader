# SnowDownloader Browser Companion

Extensão independente para Firefox e Chrome. Não usa Native Messaging, não exige o SnowDownloader Desktop e executa downloads pelo gerenciador nativo do navegador.

## Recursos da versão 0.3.0\n- Reconhecimento de links de páginas do YouTube, Vimeo, TikTok, Instagram e Facebook, com orientação específica em vez de erro genérico.\n- Diferenciação mais clara entre páginas HTML e arquivos de mídia diretos.\n\n## Recursos anteriores
- Campo para colar um link direto de vídeo ou áudio.
- Validação básica do tipo de mídia antes de iniciar o download.
- Detecção de elementos HTML5 `video` e `audio`, fontes `source` e recursos de mídia expostos na página.
- Downloads por `downloads.download` do navegador.
- Exibição da versão instalada e atalho para verificar atualizações quando o navegador oferece essa API.
- Mesma interface e lógica para Firefox e Chrome.

## Atualizações
O botão **Verificar atualizações** usa a API de verificação do Chrome quando disponível. No Firefox, a extensão informa que o próprio navegador gerencia as atualizações pela Mozilla Add-ons (AMO).

Para receber atualizações sem baixar novos ZIPs manualmente, a extensão precisa ser publicada e instalada pelas lojas oficiais:
- Chrome Web Store: https://chromewebstore.google.com/
- Firefox Add-ons (AMO): https://addons.mozilla.org/

Extensões carregadas manualmente (Chrome em modo de desenvolvedor ou Firefox temporário) não têm o fluxo normal de atualização automática das lojas. O botão não substitui a publicação nem consegue atualizar esses pacotes locais.

## Instalar para teste no macOS
Baixe o artefato **SnowDownloader-Extensions** no GitHub Actions e extraia o arquivo baixado. Depois extraia o ZIP do navegador desejado.

### Chrome
1. Abra `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação**.
4. Selecione a pasta extraída que contém `manifest.json`.

### Firefox
1. Abra `about:debugging#/runtime/this-firefox`.
2. Clique em **Carregar extensão temporária…**.
3. Selecione o `manifest.json` da pasta extraída.

## Uso
1. Abra a extensão.
2. Cole um link direto de vídeo/áudio (por exemplo, MP4, WebM, MP3 ou M4A) e clique em **Baixar agora**; ou
3. Abra uma página com um player HTML5, clique em **Detectar vídeo nesta página**, selecione a fonte encontrada e baixe.

## Limitações honestas
A extensão baixa mídias diretas que o navegador consegue acessar. Ela ainda não converte playlists HLS/DASH (`.m3u8`/`.mpd`) em arquivos, não extrai streams proprietários de plataformas como YouTube, não contorna DRM e não garante mídias que dependam de tokens privados, cookies especiais ou APIs internas do site. Links `blob:` também não podem ser baixados diretamente pelo processo em segundo plano. Essas capacidades exigem extratores e tratamento de streaming específicos, que serão implementados separadamente sem tornar a extensão dependente do Desktop.

## Gerar pacotes
No macOS ou Linux, a partir da raiz do repositório:

```bash
bash browser/build.sh
```

No Windows, execute `browser/build.ps1` no PowerShell.
