const api = globalThis.browser ?? globalThis.chrome;
const $ = (id) => document.getElementById(id);
const urlInput = $("video-url");
const downloadButton = $("download");
const detectButton = $("detect");
const feedback = $("feedback");
let candidates = [];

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
  candidates.forEach((item, index) => {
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

urlInput.addEventListener("input", updateDownloadState);

detectButton.addEventListener("click", async () => {
  detectButton.disabled = true;
  setFeedback("Procurando vídeos e áudios nesta página…");
  renderCandidates([]);
  try {
    const result = await api.runtime.sendMessage({ type: "scan-page" });
    renderCandidates(result.candidates);
    if (!result.candidates.length) {
      setFeedback(result.unsupported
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

updateDownloadState();