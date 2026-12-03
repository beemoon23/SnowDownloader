const api = globalThis.browser ?? globalThis.chrome;
const HOST = "com.snowdownloader.bridge";
const FILES = new Set(["7z","avi","csv","flac","gif","gz","jpeg","jpg","m4a","m4v","mkv","mov","mp3","mp4","mpeg","mpg","ogg","opus","pdf","png","rar","tar","wav","webm","zip"]);
function direct(url) {
 try { const u=new URL(url); const name=u.pathname.split("/").pop()||""; const ext=name.includes(".")?name.split(".").pop().toLowerCase():""; return ["http:","https:"].includes(u.protocol)&&FILES.has(ext); }
 catch { return false; }
}
async function tab() { const list=await api.tabs.query({active:true,lastFocusedWindow:true}); return list[0]||null; }
function nativeEnqueue(url) {
 return new Promise((resolve,reject)=>{
  let done=false; const port=api.runtime.connectNative(HOST);
  const finish=(err,value)=>{if(done)return;done=true;try{port.disconnect()}catch{};err?reject(err):resolve(value)};
  port.onMessage.addListener(m=>m?.ok?finish(null,m):finish(new Error(m?.error||"O aplicativo recusou o link.")));
  port.onDisconnect.addListener(()=>{const reason=api.runtime.lastError?.message;if(!done)finish(new Error(reason||"Não foi possível conectar ao SnowDownloader."))});
  port.postMessage({type:"enqueue",url});
 });
}
api.runtime.onMessage.addListener(msg=>{
 if(msg?.type==="inspect") return tab().then(t=>({url:t?.url||"",title:t?.title||"",direct:direct(t?.url||"")}));
 if(msg?.type==="download") return tab().then(async t=>{if(!t?.url||!direct(t.url))throw new Error("Não é um arquivo direto compatível.");const id=await api.downloads.download({url:t.url,saveAs:true,conflictAction:"uniquify"});return {ok:true,id};});
 if(msg?.type==="desktop") return tab().then(t=>{if(!t?.url||!/^https?:\/\//i.test(t.url))throw new Error("A aba não tem uma URL HTTP/HTTPS válida.");return nativeEnqueue(t.url)});
});
