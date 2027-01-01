"""Receiver smoke test against a synthetic chunked HTTP server; requires Python Playwright + Chromium."""
import math
import os
import socket
import struct
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from playwright.sync_api import sync_playwright

PAGE = (Path(__file__).resolve().parents[1] / "Source" / "PhoneReceiver.html").read_bytes()
RATE = 48000
REPORTS = []
ENDED_INTENTS = set()
BLOCK = b"".join(struct.pack("<hh", int(12000*math.sin(2*math.pi*440*i/RATE)), -3000) for i in range(RATE//50))
class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    def log_message(self, *args): pass
    def do_GET(self):
        if self.path == "/token/":
            self.send_response(200); self.send_header("Content-Type","text/html"); self.send_header("Content-Length",str(len(PAGE))); self.end_headers(); self.wfile.write(PAGE)
        elif self.path == "/token/audio":
            intent = self.headers.get("X-SBAB-Intent")
            if intent in ENDED_INTENTS:
                body=b"Disconnected by the PC. Tap Start listening to join again."
                self.send_response(410); self.send_header("Content-Length",str(len(body))); self.send_header("Connection","close"); self.end_headers(); self.wfile.write(body); return
            self.send_response(200); self.send_header("X-SBAB-Receiver","a"*32); self.send_header("X-SBAB-Role","controller"); self.send_header("X-SBAB-Timing","1"); self.send_header("Content-Type","application/octet-stream"); self.send_header("Transfer-Encoding","chunked"); self.send_header("Connection","close"); self.end_headers()
            def chunk(data):
                self.wfile.write(("%X\r\n" % len(data)).encode()+data+b"\r\n"); self.wfile.flush()
            try:
                header=struct.pack("<I",RATE)
                start=time.monotonic()*1000
                first=struct.pack("<d",start)+BLOCK
                chunk(header[:2]); chunk(header[2:]+first[:15]); chunk(first[15:])
                for i in range(1,250):
                    time.sleep(max(0,(start+i*20)/1000-time.monotonic()))
                    chunk(struct.pack("<d",start+i*20)+BLOCK)
                ENDED_INTENTS.add(intent); self.wfile.write(b"0\r\n\r\n"); self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError): pass
            self.close_connection=True
        elif self.path == "/token/health":
            assert self.headers.get("X-SBAB-Receiver") == "a"*32
            body=b"20/0/0"
            self.send_response(200); self.send_header("X-SBAB-Role","controller"); self.send_header("Content-Type","text/plain"); self.send_header("Content-Length",str(len(body))); self.send_header("Connection","close"); self.end_headers(); self.wfile.write(body)
        elif self.path == "/token/clock":
            assert self.headers.get("X-SBAB-Receiver") == "a"*32
            body=("%.3f"%(time.monotonic()*1000)).encode()
            self.send_response(200); self.send_header("Content-Type","text/plain"); self.send_header("Content-Length",str(len(body))); self.send_header("Connection","close"); self.end_headers(); self.wfile.write(body)
        elif self.path == "/token/latency" or self.path.startswith("/token/latency/report/"):
            assert self.headers.get("X-SBAB-Receiver") == "a"*32
            if self.path == "/token/latency":
                body=b"17"
            else:
                REPORTS.append([int(n) for n in self.path.split("/")[-7:]])
                body=b"Recorded"
            self.send_response(200); self.send_header("Content-Type","text/plain"); self.send_header("Content-Length",str(len(body))); self.send_header("Connection","close"); self.end_headers(); self.wfile.write(body)
        else:
            self.send_error(404)

with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
    # Select actual interface address without sending packets.
    try:
        sock.connect(("10.255.255.255", 1)); host=sock.getsockname()[0]
    except OSError:
        host="127.0.0.1"
server=ThreadingHTTPServer((host,0),Handler)
threading.Thread(target=server.serve_forever,daemon=True).start()
try:
    with sync_playwright() as p:
        browser=p.chromium.launch(executable_path=os.environ.get("CHROMIUM","/usr/bin/chromium"),args=["--no-sandbox","--disable-dev-shm-usage","--no-proxy-server"])
        page=browser.new_page(viewport={"width":412,"height":915})
        errors=[]; page.on("pageerror",lambda e: errors.append(str(e)))
        page.add_init_script("""window.testSamples=[]; const old=AudioBufferSourceNode.prototype.start;
        AudioBufferSourceNode.prototype.start=function(...args){
            if(this.buffer)window.testSamples.push([this.buffer.sampleRate,this.buffer.length,this.buffer.getChannelData(1)[0]]);
            return old.apply(this,args);
        };""")
        page.goto("http://%s:%d/token/"%(host,server.server_port))
        page.get_by_role("button",name="Start listening").click()
        page.wait_for_function("window.testSamples.length>=10")
        assert page.locator("#status").inner_text()=="Connected · playing PC audio"
        assert page.evaluate("testSamples.every(s=>s[0]===48000 && s[1]>=960 && s[1]<=3840 && s[1]%960===0 && Math.abs(s[2]+3000/32768)<0.000001)")
        page.get_by_role("button",name="Test phone latency").click()
        page.wait_for_function("document.getElementById('latencyResult').textContent.includes('Result sent to PC')",timeout=4000)
        assert len(REPORTS)==1
        epoch,minimum,median,maximum,queue,base,output=REPORTS[0]
        assert epoch==17 and 0<=minimum<=median<=maximum<=5000 and 0<=queue<=5000 and -1<=base<=5000 and -1<=output<=5000
        assert page.locator("#status").inner_text()=="Connected · playing PC audio"
        page.locator("#buffer").select_option("sync")
        page.wait_for_function("document.querySelector('#status').textContent.includes('synchronized playback')")
        assert page.locator("#syncInfo").inner_text().find("clock RTT")>=0
        page.locator("#buffer").select_option("0.30")
        page.wait_for_function("document.querySelector('#status').textContent.includes('playing PC audio')")
        page.get_by_role("button",name="Stop listening").click()
        assert page.locator("#status").inner_text()=="Stopped"
        page.get_by_role("button",name="Start listening").click()
        page.wait_for_function("document.getElementById('status').textContent.includes('Connected')")
        page.wait_for_function("document.getElementById('status').textContent.includes('Disconnected by the PC')",timeout=8000)
        assert page.get_by_role("button",name="Start listening").is_visible()
        assert not errors, errors
        browser.close()
    print("PASS: private HTTP receiver, fragmented header/PCM, actual Web Audio playback scheduling, five HTTP RTT probes and report during playback, stop, reconnect, EOF retry and terminal PC disconnect")
finally:
    server.shutdown(); server.server_close()
