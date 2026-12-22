#!/usr/bin/env python3
"""测试与开发用的静态文件服务器，支持 HTTP Range，并能模拟存储桶故障。

用法：range_server.py <目录> [端口]      端口缺省时自动分配，启动后打印 “PORT <端口>”。

GET /__fault?mode=<模式>&count=<次数>     之后的若干次文件请求按该模式出错：
  none | ignore-range | truncate | corrupt | status-503 | status-404 | wrong-total
GET /__log                                返回并清空请求记录。
"""
import json, os, re, signal, sys, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, unquote, urlparse

root = os.path.realpath(sys.argv[1])
lock = threading.Lock()
fault = {"mode": "none", "count": 0}
log = []


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *args):
        pass

    def reply(self, status, body=b"", headers=None):
        self.send_response(status)
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        url = urlparse(self.path)
        if url.path == "/__fault":
            q = parse_qs(url.query)
            with lock:
                fault.update(mode=q["mode"][0], count=int(q.get("count", ["1000000"])[0]))
            return self.reply(200, b"ok")
        if url.path == "/__log":
            with lock:
                body = json.dumps(log).encode()
                log.clear()
            return self.reply(200, body)
        wanted = self.headers.get("Range")
        with lock:
            log.append([url.path, wanted])
            mode = fault["mode"] if fault["count"] > 0 else "none"
            fault["count"] -= 1
        path = os.path.realpath(os.path.join(root, unquote(url.path).lstrip("/")))
        if mode.startswith("status-"):
            return self.reply(int(mode[7:]))
        if not path.startswith(root + os.sep) or not os.path.isfile(path):
            return self.reply(404)
        size = os.path.getsize(path)
        match = re.fullmatch(r"bytes=(\d+)-(\d+)", wanted or "")
        with open(path, "rb") as f:
            if not match or mode == "ignore-range":
                self.send_response(200)
                self.send_header("Content-Length", str(size))
                self.end_headers()
                try:
                    while chunk := f.read(1 << 16):
                        self.wfile.write(chunk)
                except (BrokenPipeError, ConnectionResetError):
                    self.close_connection = True
                return
            first, last = int(match[1]), min(int(match[2]), size - 1)
            if first >= size:
                return self.reply(416, headers={"Content-Range": f"bytes */{size}"})
            f.seek(first)
            body = f.read(last - first + 1)
        if mode == "corrupt":
            body = bytes([body[0] ^ 0xFF]) + body[1:]
        total = size + 1 if mode == "wrong-total" else size
        self.send_response(206)
        self.send_header("Content-Range", f"bytes {first}-{last}/{total}")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        if mode == "truncate":
            self.wfile.write(body[: len(body) // 2])
            self.wfile.flush()
            self.close_connection = True
            return
        self.wfile.write(body)


# Swift 测试运行器会把屏蔽了 SIGTERM 的信号掩码传给子进程，不解除就无法正常结束。
signal.pthread_sigmask(signal.SIG_UNBLOCK, {signal.SIGTERM})


def exit_with_parent(parent=os.getppid()):
    while os.getppid() == parent:
        time.sleep(1)
    os._exit(0)


threading.Thread(target=exit_with_parent, daemon=True).start()
server = ThreadingHTTPServer(("127.0.0.1", int(sys.argv[2]) if len(sys.argv) > 2 else 0), Handler)
server.daemon_threads = True
print("PORT", server.server_address[1], flush=True)
server.serve_forever()
