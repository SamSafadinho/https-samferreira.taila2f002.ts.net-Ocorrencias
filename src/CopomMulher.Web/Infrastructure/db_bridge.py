import json
import sqlite3
import sys
import traceback

sys.stdin.reconfigure(encoding="utf-8")
sys.stdout.reconfigure(encoding="utf-8")
sys.stderr.reconfigure(encoding="utf-8")

database_path = sys.argv[1]
connection = sqlite3.connect(database_path, timeout=5.0, isolation_level=None)
connection.row_factory = sqlite3.Row
connection.execute("PRAGMA foreign_keys=ON")
print(json.dumps({"ready": True}), flush=True)

for line in sys.stdin:
    try:
        request = json.loads(line.lstrip("\ufeff"))
        action = request.get("action")
        if action == "close":
            print(json.dumps({"ok": True, "result": None}), flush=True)
            break
        if action == "last_insert_rowid":
            result = connection.execute("SELECT last_insert_rowid()").fetchone()[0]
        else:
            cursor = connection.execute(request.get("sql", ""), request.get("values", []))
            if action == "execute":
                result = cursor.rowcount
            elif action == "scalar":
                row = cursor.fetchone()
                result = None if row is None else row[0]
            elif action == "query":
                result = [dict(row) for row in cursor.fetchall()]
            else:
                raise ValueError(f"Ação desconhecida: {action}")
        print(json.dumps({"ok": True, "result": result}, ensure_ascii=False, default=str), flush=True)
    except Exception as exc:
        print(json.dumps({"ok": False, "error": str(exc)}, ensure_ascii=False), flush=True)

connection.close()
