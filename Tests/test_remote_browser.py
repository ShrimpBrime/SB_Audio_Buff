"""Actual Chromium receiver and remote UI against a synthetic localhost server.
Does not access Windows, make media/volume changes, or expose a LAN listener.
Checks actual browser request headers under the page's no-referrer policy.
"""
import json
import os
import struct
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from playwright.sync_api import sync_playwright

PAGE = (Path(__file__).resolve().parents[1] / "Source/PhoneReceiver.html").read_bytes()
state = dict(pcReady=True, eqAvailable=True, eqTarget="Realtek <test>", activePreset="Flat",
             bypass=False, directEq=True, effectMode=0, effectAmount=15, effectMask=255,
             sleepMinutes=0, sleepRemaining=0, receiver=True, limiter=True, reduction=2.5,
             masterVolume=43, muted=False, masterOutput="Default output", masterError="",
             morePresets=0, presets=[dict(key="b0",name="Flat"),dict(key="b1",name="Music"),
             dict(key="cQmFzcw==",name='<img src=x onerror="alert(1)">')])
enabled = False
commands = []
remote_requests = []
stopped = threading.Event()
errors = []
lock = threading.Lock()

class Handler(BaseHTTPRequestHandler):
    protocol_version="HTTP/1.1"
    def log_message(self,*args): pass
    def reply(self,status,body,content_type="text/plain; charset=utf-8"):
        self.send_response(status)
        self.send_header("Content-Type",content_type)
        self.send_header("Content-Length",str(len(body)))
        self.send_header("Connection","close")
        self.send_header("Referrer-Policy","no-referrer")
        self.send_header("X-SBAB-Role","controller")
        self.end_headers()
        self.wfile.write(body)
        self.close_connection=True
    def do_GET(self):
        if self.path=="/token/": self.reply(200,PAGE,"text/html; charset=utf-8")
        elif self.path=="/token/audio":
            self.send_response(200)
            self.send_header("Content-Type","application/octet-stream")
            self.send_header("X-SBAB-Receiver","a"*32)
            self.send_header("X-SBAB-Role","controller")
            self.send_header("Transfer-Encoding","chunked")
            self.send_header("Connection","close")
            self.end_headers()
            def chunk(body):
                self.wfile.write(("%X\r\n"%len(body)).encode()+body+b"\r\n")
                self.wfile.flush()
            try:
                chunk(struct.pack("<I",48000))
                block=struct.pack("<hh",12000,-4000)*960
                while not stopped.is_set():
                    chunk(block); time.sleep(.02)
                self.wfile.write(b"0\r\n\r\n");self.wfile.flush()
            except (OSError,ConnectionResetError): pass
            self.close_connection=True
        else: self.reply(404,b"Not found")
    def do_POST(self):
        if self.path!="/token/remote":
            self.reply(404,b"Not found");return
        host="127.0.0.1:"+str(self.server.server_port)
        body=self.rfile.read(int(self.headers["Content-Length"])).decode("ascii")
        remote_requests.append(body)
        if self.headers.get("Host")!=host or self.headers.get("Origin")!="http://"+host or self.headers.get("X-SBAB-Remote")!="1" or self.headers.get("X-SBAB-Receiver")!="a"*32:
            errors.append(dict(self.headers));self.reply(403,b"Invalid headers");return
        if not enabled:
            self.reply(403,b"Enable remote control on the PC Phone speaker card first.");return
        if body=="state":
            self.reply(200,json.dumps(state).encode(),"application/json");return
        commands.append(body)
        parts=body.split(" ")
        kind=parts[0]
        with lock:
            if kind=="volume": state["masterVolume"]=int(parts[1])
            elif kind=="mute": state["muted"]=parts[1]=="1"
            elif kind=="preset": state["activePreset"]=next(p["name"] for p in state["presets"] if p["key"]==parts[1])
            elif kind=="bypass": state["bypass"]=parts[1]=="1"
            elif kind=="effect": state["effectMode"],state["effectAmount"]=map(int,parts[1:])
            elif kind=="sleep": state["sleepMinutes"]=int(parts[1]);state["sleepRemaining"]=int(parts[1])*60
        self.reply(200,("Accepted "+body).encode())
        if kind=="stop": stopped.set()

server=ThreadingHTTPServer(("127.0.0.1",0),Handler)
threading.Thread(target=server.serve_forever,daemon=True).start()
try:
    with sync_playwright() as p:
        browser=p.chromium.launch(executable_path=os.environ.get("CHROMIUM","/usr/bin/chromium"),args=["--no-sandbox","--disable-dev-shm-usage","--no-proxy-server"])
        page=browser.new_page(viewport={"width":390,"height":844},is_mobile=True,has_touch=True)
        page.on("pageerror",lambda e:errors.append(str(e)))
        page.goto("http://127.0.0.1:%d/token/"%server.server_port)
        page.wait_for_timeout(500)
        assert not remote_requests, "Collapsed panel polled the PC"
        page.locator("#play").click()
        page.wait_for_function("document.querySelector('#status').textContent.includes('playing PC audio')")
        page.locator("#remotePanel summary").click()
        page.wait_for_function("document.querySelector('#remoteStatus').textContent.includes('Enable remote')")
        assert page.locator("#remoteControls").is_disabled()
        enabled=True
        page.wait_for_function("!document.querySelector('#remoteControls').disabled",timeout=5000)
        assert page.locator("#remoteVolume").input_value()=="43"
        assert page.locator("#remoteLimiter").inner_text().find("2.5 dB")>=0
        assert page.locator("#remotePreset option").count()==4
        assert page.locator("#remotePreset img").count()==0
        page.wait_for_function("document.querySelector('#peakL').value > -60")
        def command(selector, expected, setup=None):
            if setup: setup()
            page.locator(selector).click()
            page.wait_for_function("(expected)=>document.querySelector('#remoteResult').textContent==='Accepted '+expected",arg=expected,timeout=5000)
            page.wait_for_function("!document.querySelector('#remoteControls').disabled")
            assert commands[-1]==expected
            page.wait_for_timeout(700)
        command("#remotePrevious","previous")
        command("#remotePlay","playpause")
        command("#remoteNext","next")
        page.locator("#remoteVolume").evaluate("(el)=>{el.value='62';el.dispatchEvent(new Event('input'));el.dispatchEvent(new Event('change'));}")
        page.wait_for_function("document.querySelector('#remoteResult').textContent==='Accepted volume 62'")
        page.wait_for_timeout(700)
        command("#remoteMute","mute 1")
        command("#remoteApplyPreset","preset b1",lambda:page.locator("#remotePreset").select_option("b1"))
        command("#remoteBypass","bypass 1")
        def effect():
            page.locator("#remoteEffect").select_option("4")
            page.locator("#remoteAmount").evaluate("(el)=>{el.value='55';el.dispatchEvent(new Event('input'));}")
        command("#remoteApplyEffect","effect 4 55",effect)
        command("#remoteSetSleep","sleep 15",lambda:page.locator("#remoteSleep").select_option("15"))
        assert state["masterVolume"]==62 and state["muted"] and state["effectMode"]==4 and state["effectAmount"]==55
        assert page.locator("#status").inner_text()=="Connected · playing PC audio"
        enabled=False
        page.wait_for_function("document.querySelector('#remoteControls').disabled",timeout=5000)
        assert page.locator("#remoteStatus").inner_text().find("Enable remote")>=0
        assert page.locator("#status").inner_text()=="Connected · playing PC audio"
        enabled=True
        page.wait_for_function("!document.querySelector('#remoteControls').disabled",timeout=5000)
        page.locator("#remotePanel summary").click()
        page.wait_for_timeout(700)
        count=len(remote_requests)
        page.wait_for_timeout(2800)
        assert len(remote_requests)==count, "Collapsed panel kept polling"
        page.locator("#remotePanel summary").click()
        page.wait_for_function("!document.querySelector('#remoteControls').disabled")
        page.once("dialog",lambda d:d.dismiss())
        page.locator("#remoteStop").click();page.wait_for_timeout(200)
        assert "stop" not in commands
        page.once("dialog",lambda d:d.accept())
        page.locator("#remoteStop").click()
        page.wait_for_function("document.querySelector('#status').textContent==='PC server stopped'")
        assert commands[-1]=="stop"
        assert not errors,errors
        browser.close()
    print("PASS: actual Chromium, correct same-origin POST headers, permission, all remote controls, readback UI, audio continues, meters, collapsed polling, stop confirmation.")
finally:
    stopped.set()
    server.shutdown();server.server_close()
