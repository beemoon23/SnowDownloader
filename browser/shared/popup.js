const api = globalThis.browser ?? globalThis.chrome;
const $ = (id) => document.getElementById(id);
const directButton = $("download");
const desktopButton = $("desktop");
const feedback = $("feedback");

function showError(error) {
  feedback.textContent = error?.message || "Erro inesperado.";
}

async function inspect() {
  try {
    const info = await api.runtime.sendMessage({ type: "inspect" });
    $("title").textContent = info.title || "Página sem título";
    $("url").textContent = info.url || "Endereço indisponível";
    $("state").textContent = info.direct
      ? "Arquivo direto detectado"
      : "Esta página precisa de análise pelo aplicativo";
    directButton.disabled = !info.direct;
    desktopButton.disabled = !info.desktopAvailable || !/^https?:\/\//i.test(info.url);
    if (!info.desktopAvailable) {
      $("desktop-hint").textContent = "Desktop não conectado neste computador";
    } else {
      $("desktop-hint").textContent = "SnowDownloader Desktop disponível";
    }
  } catch (error) {
    showError(error);
  }
}

directButton.addEventListener("click", async () => {
  directButton.disabled = true;
  feedback.textContent = "Iniciando download pelo navegador…";
  try {
    await api.runtime.sendMessage({ type: "download" });
    feedback.textContent = "Download enviado ao gerenciador do navegador.";
  } catch (error) {
    showError(error);
  } finally {
    directButton.disabled = false;
  }
});

desktopButton.addEventListener("click", async () => {
  desktopButton.disabled = true;
  feedback.textContent = "Enviando ao SnowDownloader Desktop…";
  try {
    await api.runtime.sendMessage({ type: "desktop" });
    feedback.textContent = "Link enviado ao aplicativo.";
  } catch (error) {
    showError(error);
  } finally {
    desktopButton.disabled = false;
  }
});

inspect();
