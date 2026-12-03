const api = globalThis.browser ?? globalThis.chrome;
const $ = (id) => document.getElementById(id);
const urlInput = $("video-url");
const downloadButton = $("download");
const detectButton = $("detect");
const updateButton = $("update");
const feedback = $("feedback");
let candidates = [];

$("version").textContent = "v" + (api.runtime.getManifest?.().version || "—");

function setFeedback(message) {
  feedback.textContent = message || "";
}

function validHttpUrl(value) {
  try {
    const url = new URL(value.trim());
    return url.protocol === "http:" || url.protocol === "https:";
  } catch {
    return false;
  }
}

function updateDownloadState() {
  downloadButton.disabled = !validHttpUrl(urlInput.value);
}

function renderCandidates(items) {
  candidates = items || [];
  const root = $("candidates");
  root.replaceChildren();
  candidates.forEach((item) => {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "candidate";
    button.textContent = item.label || item.url;
    button.setAttribute("aria-pressed", "false");
    button.addEventListener("click", () => {
      urlInput.value = item.url;
      root.querySelectorAll("button").forEach((node) => node.setAttribute("aria-pressed", "false"));
      button.setAttribute("aria-pressed", "true");
      updateDownloadState();
      setFeedback("Fonte selecionada. Clique em Baixar agora.");
    });
    root.append(button);
  });
}

urlInput.addEventListener("input", () => {
  updateDownloadState();
  const provider = globalThis.SnowProviders?.classify(urlInput.value);
  setFeedback(provider ? provider.message : "");
});

detectButton.addEventListener("click", async () => {
  detectButton.disabled = true;
  setFeedback("Procurando vídeos e áudios nesta página…");
  renderCandidates([]);
  try {
    const result = await api.runtime.sendMessage({ type: "scan-page" });
    renderCandidates(result.candidates);
    if (!result.candidates.length) {
      setFeedback(result.provider
        ? result.provider.message
        : result.unsupported
        ? "A página usa streaming ou mídia protegida que a extensão ainda não consegue baixar diretamente."
        : "Nenhuma fonte de vídeo/áudio direta foi encontrada nesta página. Cole um link direto acima.");
    } else {
      setFeedback(result.candidates.length + " fonte(s) encontrada(s). Selecione uma para baixar.");
    }
  } catch (error) {
    setFeedback(error?.message || "Não foi possível analisar esta página.");
  } finally {
    detectButton.disabled = false;
  }
});

downloadButton.addEventListener("click", async () => {
  const url = urlInput.value.trim();
  if (!validHttpUrl(url)) return;
  downloadButton.disabled = true;
  setFeedback("Verificando a mídia e iniciando o download…");
  try {
    const result = await api.runtime.sendMessage({ type: "download-url", url });
    setFeedback("Download iniciado no navegador (ID " + result.id + ").");
  } catch (error) {
    setFeedback(error?.message || "Não foi possível iniciar o download.");
  } finally {
    updateDownloadState();
  }
});

updateButton.addEventListener("click", async () => {
  updateButton.disabled = true;
  setFeedback("Consultando o mecanismo de atualização do navegador…");
  try {
    const requestUpdateCheck = api.runtime.requestUpdateCheck;
    if (typeof requestUpdateCheck !== "function") {
      setFeedback("O Firefox verifica atualizações automaticamente pela loja. Quando a extensão estiver publicada na AMO, as novas versões serão instaladas pelo próprio Firefox. Extensões temporárias não recebem atualização automática.");
      return;
    }

    const result = await new Promise((resolve, reject) => {
      requestUpdateCheck((status, details) => {
        const lastError = api.runtime.lastError;
        if (lastError) {
          reject(new Error(lastError.message));
          return;
        }
        resolve({ status, version: details?.version });
      });
    });

    if (result.status === "update_available") {
      setFeedback("Atualização " + (result.version || "nova") + " encontrada. O Chrome fará a instalação pelo próprio navegador.");
    } else if (result.status === "no_update") {
      setFeedback("Você já está usando a versão mais recente disponível.");
    } else if (result.status === "throttled") {
      setFeedback("O Chrome limitou novas verificações por enquanto. Ele continuará verificando atualizações automaticamente.");
    } else {
      setFeedback("O navegador não informou um resultado de atualização.");
    }
  } catch (error) {
    setFeedback("Não foi possível consultar atualizações: " + (error?.message || "erro desconhecido") + ". Se a extensão foi carregada manualmente, instale pela loja para receber atualizações automáticas.");
  } finally {
    updateButton.disabled = false;
  }
});

updateDownloadState();
