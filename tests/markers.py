"""Run with the portable Streamlink Python interpreter."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(sys.executable).parents[1] / "pkgs"))
from streamlink.plugins.twitch import TwitchM3U8Parser, TwitchHLSStreamWriter

playlist = """#EXTM3U
#EXT-X-TARGETDURATION:2
#EXT-X-MEDIA-SEQUENCE:20
#EXT-X-DATERANGE:ID="stitched-ad-1",CLASS="twitch-stitched-ad",START-DATE="2026-01-01T00:00:02Z",DURATION=2.0
#EXT-X-PROGRAM-DATE-TIME:2026-01-01T00:00:00Z
#EXTINF:2,live
live.ts
#EXT-X-PROGRAM-DATE-TIME:2026-01-01T00:00:02Z
#EXTINF:2,live
ad.ts
#EXT-X-PROGRAM-DATE-TIME:2026-01-01T00:00:04Z
#EXTINF:2,Amazon
second.ts
#EXT-X-PROGRAM-DATE-TIME:2026-01-01T00:00:06Z
#EXTINF:2,live
return.ts
"""
segments = TwitchM3U8Parser().parse(playlist).segments
filtered = [TwitchHLSStreamWriter.should_filter_segment(None, s) for s in segments]
assert filtered == [False, True, True, False], filtered
print("PASS: live, stitched range, Amazon title, live")

# Exercise the installed reader, writer and logging contract over loopback.
import logging
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from io import StringIO
from streamlink import Streamlink
from streamlink.plugins.twitch import TwitchHLSStream

class Media(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass
    def do_GET(self):
        payload = {
            "/stream.m3u8": (playlist + "#EXT-X-ENDLIST\n").encode(),
            "/live.ts": b"before", "/ad.ts": b"advertisement",
            "/second.ts": b"advertisement", "/return.ts": b"after",
        }[self.path]
        self.send_response(200)
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

events = StringIO()
logging.basicConfig(stream=events, level=logging.INFO)
with ThreadingHTTPServer(("127.0.0.1", 0), Media) as server:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    try:
        session = Streamlink()
        logging.getLogger("streamlink.stream.hls").setLevel(logging.INFO)
        session.http.trust_env = False
        url = f"http://127.0.0.1:{server.server_port}/stream.m3u8"
        with TwitchHLSStream(session, url).open() as reader:
            output = b"".join(iter(lambda: reader.read(1024), b""))
        assert output == b"beforeafter", output
        assert "Filtering out segments" in events.getvalue(), events.getvalue()
        assert "Resuming stream output" in events.getvalue(), events.getvalue()
        print("PASS: filtered output and pause/resume events")
    finally:
        server.shutdown()
