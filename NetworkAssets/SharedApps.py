"""Local stdio gateway shared by the six Windows apps and SharedSetup."""
from __future__ import annotations
import json
import os
from pathlib import Path
import queue
import subprocess as sp
import sys
import threading
import re
import hashlib

BASE = Path(__file__).resolve().parent
ENGINE = BASE / "SharedSetup.exe"
APPS = ("suite", "multitunneldl", "mining-fleet", "dna", "llm", "phi")
LIMIT = 16 * 1024 * 1024
NO_UI = sp.CREATE_NO_WINDOW


def read_config():
    return json.loads((BASE / "pair.json").read_bytes())["Local"]


def verified():
    with ENGINE.open("rb") as stream:
        current = hashlib.file_digest(stream, "sha256").hexdigest()
    if current != (BASE / "control.sha256").read_text(encoding="ascii").strip().lower():
        raise ValueError("Update the local controller receipt.")
    return ENGINE


def endpoint(app):
    if app == "network":
        return [verified(), "--mcp"]
    if app not in APPS:
        raise ValueError("Unknown application")
    info = json.loads(sp.check_output([verified(), "--control", "endpoint", read_config(), app],
                                      creationflags=NO_UI, timeout=60))
    return [Path(info["Command"]), *info["Args"]]


class Client:
    def __init__(self, app):
        start = endpoint(app)
        self.messages = queue.Queue(maxsize=32)
        self.serial = 0
        self.proc = sp.Popen(start, cwd=start[0].parent, stdin=sp.PIPE, stdout=sp.PIPE,
                             stderr=sp.DEVNULL, creationflags=NO_UI)
        threading.Thread(target=self.pump, daemon=True).start()
        try:
            self.send("initialize", {"protocolVersion": "2025-03-26", "capabilities": {},
                       "clientInfo": {"name": "SharedApps", "version": "4.1.0"}})
            self.send("notifications/initialized", {}, notify=True)
            data = self.send("tools/list", {})
            self.tools = {x["name"]: x for x in data["tools"]}
            while data.get("nextCursor"):
                data = self.send("tools/list", {"cursor": data["nextCursor"]})
                self.tools.update({x["name"]: x for x in data["tools"]})
        except Exception:
            self.close()
            raise

    def close(self):
        self.proc.stdin.close()
        try:
            self.proc.wait(3)
        except sp.TimeoutExpired:
            self.proc.kill()
            self.proc.wait()

    def pump(self):
        try:
            while line := self.proc.stdout.readline(LIMIT + 1):
                if len(line) > LIMIT:
                    break
                msg = json.loads(line)
                if "id" in msg and "method" not in msg:
                    self.messages.put(msg, timeout=2)
        finally:
            self.messages.put(None, timeout=2)

    def send(self, method, params, notify=False):
        data = {"jsonrpc": "2.0", "method": method, "params": params}
        if not notify:
            self.serial += 1
            data["id"] = self.serial
        self.proc.stdin.write(json.dumps(data, allow_nan=False).encode() + b"\n")
        self.proc.stdin.flush()
        if notify:
            return
        response = self.messages.get(timeout=600 if method == "tools/call" else 90)
        if not response or response.get("id") != self.serial:
            raise OSError("Local application closed or returned an unexpected message")
        if "error" in response:
            raise ValueError(str(response["error"])[:400])
        return response["result"]


def extra(name, title, fields, optional=()):
    return {"name": "apps_" + name, "description": title, "inputSchema": {
        "type": "object", "properties": fields, "additionalProperties": False,
        "required": [key for key in fields if key not in optional]}}


class SharedApps:
    def __init__(self):
        self.processes = {}

    def service(self, name):
        if name not in ("network", *APPS):
            raise ValueError("Unknown app")
        if name not in self.processes or self.processes[name].proc.poll() is not None:
            self.processes[name] = Client(name)
        return self.processes[name]

    def tools(self):
        app = {"type": "string", "enum": list(APPS)}
        operation = {"type": "string", "description": "Original tool identifier from apps_find"}
        return [*self.service("network").tools.values(),
                extra("find", "Find local functions in one app. Use a short search string or the next offset.",
                      {"app":app, "query":{"type":"string"}, "offset":{"type":"integer","minimum":0}}, ("query","offset")),
                extra("schema","Get the original function description and structured argument schema.",
                      {"app":app,"tool":operation}),
                extra("call","Call one local app tool, preserving its original permissions. Review apps_schema first. Ask the user before changing data, using credentials, controlling hardware or sending content.",
                      {"app":app,"tool":operation,"arguments":{"type":"object"}})]

    def invoke(self, name, args):
        if name not in {x["name"] for x in self.tools()}:
            raise ValueError("Tool missing")
        if name not in ("apps_find","apps_schema","apps_call"):
            return self.service("network").send("tools/call", {"name":name, "arguments":args})
        app = self.service(args["app"])
        if name == "apps_find":
            term = args.get("query","").casefold()
            offset = args.get("offset",0)
            if type(offset) is not int or offset < 0:
                raise ValueError("Invalid offset")
            items = [{"tool":k,"description":v.get("description","")[:350]} for k,v in app.tools.items()
                     if term in (k+" "+v.get("description","")).casefold()]
            return content({"total":len(items),"items":items[offset:offset+25],
                            "next":offset+25 if len(items)>offset+25 else None})
        tool=args["tool"]
        if tool not in app.tools:
            raise ValueError("Unknown operation")
        if name=="apps_schema":
            return content(app.tools[tool])
        if not isinstance(args["arguments"],dict):
            raise ValueError("Expected an object")
        return app.send("tools/call",{"name":tool,"arguments":args["arguments"]})

    def close(self):
        for app in self.processes.values():
            app.close()


def content(value):
    return {"content":[{"type":"text","text":json.dumps(value,ensure_ascii=False)}]}


def handle(hub, msg):
    method=msg["method"]
    if method=="initialize":
        return {"protocolVersion":msg.get("params",{}).get("protocolVersion","2025-03-26"),
                "capabilities":{"tools":{}},"serverInfo":{"name":"SharedApps","version":"4.1.0"},
                "instructions":"Six apps share apps_catalog and apps_state. Use apps_find, apps_schema and apps_call for local app tools. Keep native action policies and approval requirements. For remote actions select the PC explicitly. Never forward secrets."}
    if method=="tools/list":
        return {"tools":hub.tools()}
    if method=="tools/call":
        args=msg["params"]
        try:
            return hub.invoke(args["name"],args.get("arguments",{}))
        except Exception as exc:
            return dict(isError=True,**content(str(exc)))
    if method=="ping":
        return {}
    raise ValueError("Unknown method")


def main():
    hub=SharedApps()
    try:
        if len(sys.argv)>1:
            if sys.argv[1:]==["--gui"]:
                return sp.call([verified(),"--network"])
            if sys.argv[1:]==["--mcp"]:
                pass
            elif sys.argv[1:]==["tools"]:
                print(json.dumps(hub.tools(),ensure_ascii=False,indent=2))
                return 0
            else:
                result=hub.invoke(sys.argv[1],json.load(sys.stdin))
                print(json.dumps(result,ensure_ascii=False))
                return int(bool(result.get("isError")))
        for line in sys.stdin.buffer:
            token=None
            try:
                if len(line)>LIMIT:
                    return 2
                msg=json.loads(line)
                if "id" not in msg:
                    continue
                token=msg["id"]
                response={"result":handle(hub,msg)}
            except Exception as exc:
                response={"error":{"code":-32602,"message":str(exc)[:240]}}
            print(json.dumps(dict(jsonrpc="2.0",id=token,**response)),flush=True)
        return 0
    finally:
        hub.close()


if __name__=="__main__":
    sys.exit(main())
