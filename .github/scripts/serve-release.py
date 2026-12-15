"""Serves a folder of release files on 127.0.0.1, for testing the install scripts.

Every file is sent as application/octet-stream, as GitHub sends release downloads, so the test
covers how PowerShell's `irm` and curl handle them. Usage: serve-release.py <folder> <port>
"""

import functools
import http.server
import sys


class ReleaseFiles(http.server.SimpleHTTPRequestHandler):
    def guess_type(self, path):
        return "application/octet-stream"

    def log_message(self, format, *args):
        pass


folder, port = sys.argv[1], int(sys.argv[2])
handler = functools.partial(ReleaseFiles, directory=folder)
http.server.ThreadingHTTPServer(("127.0.0.1", port), handler).serve_forever()
