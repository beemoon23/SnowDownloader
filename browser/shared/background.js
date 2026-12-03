const api = globalThis.browser ?? globalThis.chrome;
const HOST = "com.snowdownloader.bridge";
const FILES = new Set(["7z","avi","csv","flac","gif","gz","jpeg","jpg","m4a","m4v","mkv","mov","mp3","mp4","mpeg","mpg","ogg","opus","pdf","png","rar","tar","wav","webm","zip"]);

function direct(url) {
  try {
    const parsed = new URL(url);
    const leaf = parsed.pathname.split("/").pop() || "";
    const extension = leaf.includes(".") ? leaf.split(".").pop().toLowerCase() : "";
    return ["http:", "https:"].includes(parsed.protocol) && FILES.has(extension);
  } catch {
    return false;
  }
}

async function activeTab() {
  const tabs = await api.tabs.query({ active: true, lastFocusedWindow: true });
  return tabs[0] || null;
}

function nativeHostAvailable() {
  return new Promise((resolve) => {
    let settled = false;
    let port;
    const finish = (available) => {
      if (settled) return;
      settled = true;
      try { port?.disconnect(); } catch {}
      resolve(available);
    };
    try {
      port = api.runtime.connectNative(HOST);
      port.onMessage.addListener(() => finish(true));
      port.onDisconnect.addListener(() => finish(!api.runtime.lastError));
      // A registered Native Messaging host starts and remains connected while idle.
      // Disconnect after a short probe so the host exits cleanly without a request.
      setTimeout(() => finish(true), 500);
    } catch {
      finish(false);
    }
  });
}

function nativeEnqueue(url) {
  return new Promise((resolve, reject) => {
    let settled = false;
    const port = api.runtime.connectNative(HOST);
    const finish = (error, value) => {
      if (settled) return;
      settled = true;
      try { port.disconnect(); } catch {}
      error ? reject(error) : resolve(value);
    };
    port.onMessage.addListener((message) => message?.ok
      ? finish(null, message)
      : finish(new Error(message?.error || "O aplicativo recusou o link.")));
    port.onDisconnect.addListener(() => {
      const reason = api.runtime.lastError?.message;
      if (!settled) finish(new Error(reason || "Não foi possível conectar ao SnowDownloader Desktop."));
    });
    port.postMessage({ type: "enqueue", url });
  });
}

api.runtime.onMessage.addListener((message) => {
  if (message?.type === "inspect") {
    return Promise.all([activeTab(), nativeHostAvailable()]).then(([tab, desktopAvailable]) => ({
      url: tab?.url || "",
      title: tab?.title || "",
      direct: direct(tab?.url || ""),
      desktopAvailable
    }));
  }
  if (message?.type === "download") {
    return activeTab().then(async (tab) => {
      if (!tab?.url || !direct(tab.url)) throw new Error("Não é um arquivo direto compatível.");
      const id = await api.downloads.download({ url: tab.url, saveAs: true, conflictAction: "uniquify" });
      return { ok: true, id };
    });
  }
  if (message?.type === "desktop") {
    return activeTab().then((tab) => {
      if (!tab?.url || !/^https?:\/\//i.test(tab.url)) throw new Error("A aba não tem uma URL HTTP/HTTPS válida.");
      return nativeEnqueue(tab.url);
    });
  }
  return undefined;
});
