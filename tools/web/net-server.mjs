// A small server for the network sample: JSON, an echo with request headers, an error status, a slow answer, server-sent events, a path without
// CORS headers, and a WebSocket echo. Used by samples/NetProbe (native) and samples/NetProbe.Browser (through tools/web/run-network.mjs).
//
//   node tools/web/net-server.mjs [port]      prints the origin it listens on

import { createServer } from 'node:http';
import { createHash } from 'node:crypto';

export async function startServer(port = 0) {
  const cors = { 'access-control-allow-origin': '*', 'access-control-allow-headers': 'authorization, x-app, content-type', 'access-control-expose-headers': 'x-reply' };
  const server = createServer(async (req, res) => {
    const path = new URL(req.url, 'http://x').pathname;
    if (req.method === 'OPTIONS') { res.writeHead(204, { ...cors, 'access-control-allow-methods': 'GET, POST' }); res.end(); return; }
    if (path === '/json') { res.writeHead(200, { ...cors, 'content-type': 'application/json' }); res.end('{"hello":"world"}'); return; }
    if (path === '/echo') {
      const chunks = []; for await (const c of req) chunks.push(c);
      res.writeHead(200, { ...cors, 'content-type': 'application/json', 'x-reply': 'ok' });
      res.end(JSON.stringify({ auth: req.headers.authorization ?? null, app: req.headers['x-app'] ?? null, body: Buffer.concat(chunks).toString() }));
      return;
    }
    if (path.startsWith('/status/')) { res.writeHead(Number(path.slice(8)), cors); res.end('no'); return; }
    if (path === '/slow') { setTimeout(() => { res.writeHead(200, cors); res.end('late'); }, 5000); return; }
    if (path === '/no-cors') { res.writeHead(200, { 'content-type': 'text/plain' }); res.end('visible to a desktop app'); return; }
    if (path === '/sse') {
      res.writeHead(200, { ...cors, 'content-type': 'text/event-stream', 'cache-control': 'no-store' });
      let n = 0;
      const timer = setInterval(() => { res.write(`data: tick${++n}\n\n`); if (n === 3) { clearInterval(timer); res.end(); } }, 250);
      req.on('close', () => clearInterval(timer));
      return;
    }
    res.writeHead(404, cors); res.end('not found');
  });
  server.on('upgrade', (req, socket) => {
    if (new URL(req.url, 'http://x').pathname !== '/ws') { socket.destroy(); return; }
    const accept = createHash('sha1').update(req.headers['sec-websocket-key'] + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64');
    socket.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`);
    let buf = Buffer.alloc(0);
    socket.on('data', (d) => {
      buf = Buffer.concat([buf, d]);
      // Client frames are masked and, here, shorter than 126 bytes.
      while (buf.length >= 6) {
        const op = buf[0] & 0x0f, len = buf[1] & 0x7f;
        if (len > 125 || buf.length < 6 + len) return;
        const mask = buf.subarray(2, 6), data = Buffer.from(buf.subarray(6, 6 + len)).map((b, i) => b ^ mask[i % 4]);
        buf = buf.subarray(6 + len);
        if (op === 8) { socket.end(Buffer.from([0x88, 0])); return; }
        if (op === 1 || op === 2) socket.write(Buffer.concat([Buffer.from([0x80 | op, data.length]), data]));
      }
    });
  });
  await new Promise((r) => server.listen(port, '127.0.0.1', r));
  return { server, origin: `http://127.0.0.1:${server.address().port}` };
}

if (import.meta.url === `file://${process.argv[1]}`) {
  const { origin } = await startServer(Number(process.argv[2] ?? 0));
  console.log(origin);
}
