#!/usr/bin/env node
import fs from "node:fs";
import path from "node:path";
import http from "node:http";
import https from "node:https";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
function arg(name, fallback) {
  const i = args.indexOf(name);
  return i >= 0 && args[i + 1] ? args[i + 1] : fallback;
}
const SITE_ROOT = path.resolve(arg("--site", path.join(HERE, "www")));
const HOST = arg("--host", "127.0.0.1");
const PORT = Number(arg("--port", process.env.ALGORITHOMUS_PORT || "41816"));
const OFFICIAL_HOST = "algorithomus.com.br";
const OFFICIAL_ORIGIN = "https://" + OFFICIAL_HOST;

const MIME = {
  ".html":"text/html; charset=utf-8", ".htm":"text/html; charset=utf-8",
  ".css":"text/css; charset=utf-8", ".js":"application/javascript; charset=utf-8",
  ".mjs":"text/javascript; charset=utf-8", ".json":"application/json; charset=utf-8",
  ".webmanifest":"application/manifest+json; charset=utf-8", ".svg":"image/svg+xml",
  ".png":"image/png", ".webp":"image/webp", ".jpg":"image/jpeg", ".jpeg":"image/jpeg",
  ".gif":"image/gif", ".ico":"image/x-icon", ".mp3":"audio/mpeg", ".ogg":"audio/ogg",
  ".oga":"audio/ogg", ".wav":"audio/wav", ".m4a":"audio/mp4", ".mp4":"video/mp4",
  ".webm":"video/webm", ".vtt":"text/vtt", ".woff":"font/woff", ".woff2":"font/woff2",
  ".ttf":"font/ttf", ".otf":"font/otf", ".wasm":"application/wasm",
  ".txt":"text/plain; charset=utf-8"
};

function send(res, status, body, type = "text/plain; charset=utf-8") {
  if (res.headersSent) return res.destroy();
  res.writeHead(status, {
    "Content-Type": type,
    "Cache-Control": "no-store",
    "X-Content-Type-Options": "nosniff"
  });
  res.end(body);
}
function isApiPath(pathname) {
  return pathname === "/api" || pathname.startsWith("/api/");
}
function safeFilePath(pathname) {
  let decoded;
  try { decoded = decodeURIComponent(pathname); }
  catch { return null; }
  decoded = decoded.replaceAll("\\", "/");
  while (decoded.startsWith("/")) decoded = decoded.slice(1);
  const parts = decoded.split("/");
  if (parts.some(part => part === ".." || part === ".")) return null;
  const requested = decoded || "index.html";
  const resolved = path.resolve(SITE_ROOT, requested);
  if (resolved !== SITE_ROOT && !resolved.startsWith(SITE_ROOT + path.sep)) return null;
  try {
    if (fs.existsSync(resolved) && fs.statSync(resolved).isDirectory()) {
      return path.join(resolved, "index.html");
    }
  } catch {
    return null;
  }
  return resolved;
}
function rewriteCookie(cookie) {
  return String(cookie).replace(/;\s*domain=\.?([a-z0-9-]+\.)*algorithomus\.com\.br/ig, "");
}
function proxyOfficial(req, res, parsedUrl, localOrigin) {
  const headers = { ...req.headers };
  delete headers.host;
  delete headers.connection;
  delete headers["content-length"] && delete headers["transfer-encoding"];
  headers.host = OFFICIAL_HOST;
  headers.origin = OFFICIAL_ORIGIN;
  headers.referer = OFFICIAL_ORIGIN + "/";
  const upstream = https.request({
    hostname: OFFICIAL_HOST,
    port: 443,
    method: req.method,
    path: parsedUrl.pathname + parsedUrl.search,
    headers
  }, remote => {
    const responseHeaders = { ...remote.headers };
    if (responseHeaders["set-cookie"]) {
      responseHeaders["set-cookie"] = responseHeaders["set-cookie"].map(rewriteCookie);
    }
    if (responseHeaders.location) {
      responseHeaders.location = String(responseHeaders.location)
        .replace(/^https?:\/\/(?:www\.)?algorithomus\.com\.br/i, localOrigin);
    }
    res.writeHead(remote.statusCode || 502, responseHeaders);
    remote.pipe(res);
  });
  upstream.setTimeout(30000, () => upstream.destroy(new Error("Tempo limite do servidor oficial.")));
  upstream.on("error", error => {
    send(res, 502, "Servidor oficial Algorithomus indisponível: " + error.message);
  });
  req.pipe(upstream);
}

const server = http.createServer((req, res) => {
  const localOrigin = "http://localhost:" + server.address().port;
  let parsed;
  try { parsed = new URL(req.url || "/", localOrigin); }
  catch { send(res, 400, "URL inválida."); return; }

  if (parsed.pathname === "/healthz") {
    send(res, 200, "ALGORITHOMUS_AHARG_DESKTOP_READY");
    return;
  }
  if (isApiPath(parsed.pathname) || !["GET", "HEAD"].includes(req.method || "GET")) {
    proxyOfficial(req, res, parsed, localOrigin);
    return;
  }

  const localFile = safeFilePath(parsed.pathname);
  if (!localFile) { send(res, 400, "Caminho inválido."); return; }
  try {
    if (fs.existsSync(localFile) && fs.statSync(localFile).isFile()) {
      const extension = path.extname(localFile).toLowerCase();
      const html = extension === ".html" || extension === ".htm";
      res.writeHead(200, {
        "Content-Type": MIME[extension] || "application/octet-stream",
        "Cache-Control": html ? "no-cache" : "public, max-age=3600",
        "X-Content-Type-Options": "nosniff"
      });
      if (req.method === "HEAD") res.end();
      else fs.createReadStream(localFile).pipe(res);
      return;
    }
  } catch (error) {
    send(res, 500, "Falha ao ler arquivo local: " + error.message);
    return;
  }

  // Static files that were not part of the current offline package can still
  // be fetched from the official server while connected.
  proxyOfficial(req, res, parsed, localOrigin);
});

server.listen(PORT, HOST, () => {
  console.log("READY http://localhost:" + server.address().port + "/");
  console.log("SITE " + SITE_ROOT);
  console.log("BIND " + HOST + ":" + server.address().port);
});
server.on("error", error => {
  console.error("[Algorithomus Linux/ChromeOS]", error);
  process.exitCode = 1;
});
