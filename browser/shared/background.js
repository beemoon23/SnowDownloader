importScripts("providers.js");
if (typeof importScripts === "function") importScripts("providers.js");
const api = globalThis.browser ?? globalThis.chrome;
const MEDIA_EXTENSIONS = new Set(["3gp","aac","avi","flac","m4a","m4v","mkv","mov","mp3","mp4","mpeg","mpg","oga","ogg","ogv","opus","wav","webm"]);
const MEDIA_MIME = /^(video|audio)\//i;

function isHttpUrl(value) {
  try {
    const url = new URL(value);
    return url.protocol === "http:" || url.protocol === "https:";
  } catch {
    return false;
  }
}

function extensionOf(value) {
  try {
    const path = new URL(value).pathname;
    const leaf = path.split("/").pop() || "";
    return leaf.includes(".") ? leaf.split(".").pop().toLowerCase() : "";
  } catch {
    return "";
  }
}

async function activeTab() {
  const tabs = await api.tabs.query({ active: true, lastFocusedWindow: true });
  return tabs[0] || null;
}

async function scanActivePage() {
  const tab = await activeTab();
  if (!tab?.id || !/^https?:\/\//i.test(tab.url || "")) {
    throw new Error("Abra primeiro uma página com vídeo.");
  }
  const provider = globalThis.SnowProviders.classify(tab.url);
  const provider = globalThis.SnowProviders.classify(tab.url);
  const results = await api.scripting.executeScript({
    target: { tabId: tab.id },
    func: () => {
      const found = new Map();
      const add = (raw, label) => {
        if (!raw || raw.startsWith("blob:") || raw.startsWith("data:")) return;
        try {
          const url = new URL(raw, location.href);
          if (!["http:", "https:"].includes(url.protocol)) return;
          found.set(url.href, { url: url.href, label });
        } catch {}
      };
      document.querySelectorAll("video, audio").forEach((media, index) => {
        add(media.currentSrc, "Mídia " + (index + 1) + " — fonte atual");
        add(media.src, "Mídia " + (index + 1));
        media.querySelectorAll("source").forEach((source) => add(source.src, "Fonte de mídia"));
      });
      performance.getEntriesByType("resource").forEach((entry) => {
        if (/\.(mp4|webm|mov|m4v|mp3|m4a|ogg|ogv|mpd|m3u8)(?:$|[?#])/i.test(entry.name)) {
          add(entry.name, "Recurso de mídia");
        }
      });
      return [...found.values()].slice(0, 20);
    }
  });
  const candidates = results?.[0]?.result || [];
  const unsupported = candidates.length === 0 && await pageHasStreaming(tab.id);
  return { candidates, unsupported, provider };
}

async function pageHasStreaming(tabId) {
  try {
    const result = await api.scripting.executeScript({
      target: { tabId },
      func: () => performance.getEntriesByType("resource").some((entry) => /\.(m3u8|mpd)(?:$|[?#])/i.test(entry.name))
    });
    return Boolean(result?.[0]?.result);
  } catch {
    return false;
  }
}

async function verifyMedia(url) {
  const extension = extensionOf(url);
  if (MEDIA_EXTENSIONS.has(extension)) return true;
  try {
    const response = await fetch(url, { method: "HEAD", redirect: "follow" });
    const type = response.headers.get("content-type") || "";
    if (MEDIA_MIME.test(type)) return true;
    if (/mpegurl|dash\+xml/i.test(type)) {
      throw new Error("Este link usa streaming HLS/DASH. A extensão ainda não monta esses fluxos em um arquivo.");
    }
    if (response.ok && type && !/octet-stream/i.test(type)) {
      throw new Error("Este endereço parece ser uma página ou documento (" + type + "), não um arquivo de mídia direto. Cole a URL do arquivo de vídeo/áudio.");
    }
    if (response.status === 403 || response.status === 405) {
      throw new Error("O servidor bloqueou a verificação do link. Tente um endereço direto terminado em .mp4, .webm ou outro formato de mídia.");
    }
    return true;
  } catch (error) {
    if (error instanceof TypeError) {
      throw new Error("Não foi possível validar esse endereço. Use um link direto de vídeo/áudio (MP4, WebM, MP3 etc.).");
    }
    throw error;
  }
}

api.runtime.onMessage.addListener((message) => {
  if (message?.type === "scan-page") {
    return scanActivePage();
  }
  if (message?.type === "download-url") {
    return (async () => {
      const url = String(message.url || "").trim();
      if (!isHttpUrl(url)) throw new Error("Informe um endereço HTTP ou HTTPS válido.");
      const provider = globalThis.SnowProviders.classify(url);
      if (provider) throw new Error(provider.message);
      if (/\.(m3u8|mpd)(?:$|[?#])/i.test(url)) {
        throw new Error("Este link usa streaming HLS/DASH. A extensão ainda não monta esses fluxos em um arquivo.");
      }
      await verifyMedia(url);
      const id = await api.downloads.download({
        url,
        saveAs: true,
        conflictAction: "uniquify"
      });
      return { ok: true, id };
    })();
  }
  return undefined;
});