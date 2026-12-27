// Keeps the app working offline. It opens from the saved copy, then quietly
// fetches the newest files so an update shows up the next time it's opened.
const CACHE = "card-payoff-planner-v1";
const FILES = ["./", "manifest.webmanifest", "bank_rules.json", "icon-192.png", "icon-512.png", "icon-maskable.png", "icon-180.png"];

self.addEventListener("install", e => {
  e.waitUntil(caches.open(CACHE).then(c => c.addAll(FILES)).then(() => self.skipWaiting()));
});
self.addEventListener("activate", e => {
  e.waitUntil(caches.keys()
    .then(keys => Promise.all(keys.filter(k => k.startsWith("card-payoff-planner-") && k !== CACHE).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});
self.addEventListener("fetch", e => {
  const url = new URL(e.request.url);
  if (e.request.method !== "GET" || url.origin !== location.origin || !url.href.startsWith(self.registration.scope)) return;
  const key = e.request.mode === "navigate" ? "./" : e.request;
  const fresh = fetch(e.request, {cache: "no-cache"}).then(async r => {
    if (r.ok) await (await caches.open(CACHE)).put(key, r.clone());
    return r;
  });
  e.waitUntil(fresh.catch(() => {}));
  if (url.pathname.endsWith("/bank_rules.json")) {  // bank rules: newest first, saved copy when offline
    e.respondWith(fresh.catch(async () => (await (await caches.open(CACHE)).match(key)) || Response.error()));
    return;
  }
  e.respondWith(caches.open(CACHE).then(c => c.match(key)).then(hit => hit || fresh));
});
