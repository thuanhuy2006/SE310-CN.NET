"""Khung chạy test trọn luồng: bật app trên database riêng, nhận email, chụp ảnh, ghi kết quả."""
import contextlib
import json
import os
import secrets
import socket
import sqlite3
import subprocess
import time
import urllib.request
from email import message_from_bytes, policy
from pathlib import Path

from aiosmtpd.controller import Controller
from PIL import Image, ImageDraw, ImageFont

PORT = int(os.environ.get("E2E_PORT", "5190"))
BASE = f"http://localhost:{PORT}"
SMTP_PORT = int(os.environ.get("E2E_SMTP_PORT", "2590"))
APP_DIR = Path(os.environ["E2E_APP_DIR"])          # thư mục dotnet publish
WORK = Path(os.environ["E2E_WORK_DIR"])            # database, tệp mẫu, log
SHOTS = Path(os.environ["E2E_SHOT_DIR"])           # ảnh chụp
SQL_CONNECTION = os.environ.get("E2E_SQL_CONNECTION")  # đặt biến này để chạy trên SQL Server thay cho SQLite
DOTNET = os.environ.get("E2E_DOTNET", "dotnet")
PASSWORD = "Aa1!" + secrets.token_urlsafe(12)      # mỗi lần chạy một mật khẩu, không ghi ra đâu cả

PAGES: list = []                                   # mọi trang đang mở, để chụp lại khi một ca hỏng
RESULTS: list[dict] = []
MAILS: list[dict] = []


class Mailbox:
    async def handle_DATA(self, server, session, envelope):
        msg = message_from_bytes(envelope.content, policy=policy.default)
        html = msg.get_body(("html",))
        MAILS.append({"to": envelope.rcpt_tos, "subject": str(msg["subject"]), "html": html.get_content() if html else ""})
        return "250 OK"


def start_mailbox() -> Controller:
    controller = Controller(Mailbox(), hostname="127.0.0.1", port=SMTP_PORT)
    controller.start()
    return controller


class App:
    """App chạy từ bản publish. restart(...) đổi các mốc thời gian để không phải chờ 15 phút, 48 giờ, 7 ngày."""

    def __init__(self):
        self.process = None
        self.log = open(WORK / "app.log", "a", encoding="utf-8")

    def environment(self, **ordering):
        env = os.environ | {
            "ASPNETCORE_ENVIRONMENT": "Development",
            "BootstrapAdmin__Email": "admin@bookhaven.local",
            "BootstrapAdmin__Password": PASSWORD,
            "VnPay__TmnCode": "", "VnPay__HashSecret": "",   # luôn dùng trang giả lập
            "Email__Host": "127.0.0.1", "Email__Port": str(SMTP_PORT), "Email__Security": "None",
            "Email__UserName": "", "Email__Password": "", "Email__AppBaseUrl": BASE,
        } | {f"Ordering__{k}": v for k, v in ordering.items()}
        if SQL_CONNECTION:
            env |= {"Database__Provider": "SqlServer", "ConnectionStrings__DefaultConnection": SQL_CONNECTION}
        else:
            env |= {"Database__Provider": "Sqlite", "ConnectionStrings__DefaultConnection": f"Data Source={WORK / 'e2e.db'}"}
        return env

    def seed_sql_server(self):
        """Nạp dữ liệu mẫu vào database SQL Server trống (đã chạy dotnet ef database update)."""
        subprocess.run([DOTNET, str(APP_DIR / "BookHaven.Web.dll"), "--seed-sql-demo"], cwd=APP_DIR,
                       env=self.environment(), stdout=self.log, stderr=subprocess.STDOUT, check=True, timeout=300)

    def start(self, **ordering):
        with socket.socket() as probe:
            if probe.connect_ex(("127.0.0.1", PORT)) == 0:
                raise RuntimeError(f"Cổng {PORT} đang bận, đặt E2E_PORT khác.")
        env = self.environment(**ordering)
        self.process = subprocess.Popen([DOTNET, str(APP_DIR / "BookHaven.Web.dll"), "--urls", BASE],
                                        cwd=APP_DIR, env=env, stdout=self.log, stderr=subprocess.STDOUT)
        deadline = time.time() + 60
        while time.time() < deadline:
            if self.process.poll() is not None:
                raise RuntimeError(f"App dừng ngay khi khởi động, xem {WORK / 'app.log'}")
            with contextlib.suppress(OSError):
                urllib.request.urlopen(BASE, timeout=5).close()
                return
            time.sleep(0.3)
        raise RuntimeError("App không khởi động trong 60 giây.")

    def stop(self):
        if self.process and self.process.poll() is None:
            self.process.terminate()
            self.process.wait(20)

    def restart(self, **ordering):
        self.stop()
        self.start(**ordering)


# SQL Server: dùng SqlClient có sẵn trong Windows PowerShell nên không cần cài thêm driver. Tham số đi qua biến môi trường.
SQL_SCRIPT = """
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$c = New-Object Data.SqlClient.SqlConnection $env:E2E_SQL_CONNECTION; $c.Open()
$q = $c.CreateCommand(); $q.CommandText = $env:E2E_SQL_TEXT; $i = 0
foreach ($v in @($env:E2E_SQL_ARGS | ConvertFrom-Json | ForEach-Object { $_ })) { [void]$q.Parameters.AddWithValue("@p$i", $v); $i++ }
$r = $q.ExecuteReader(); $rows = @()
while ($r.Read()) { $rows += ,@(for ($k = 0; $k -lt $r.FieldCount; $k++) { $r.GetValue($k) }) }
$c.Close(); ConvertTo-Json -Compress -InputObject $rows
"""


def sql_server(sql: str, args):
    for number in range(len(args)):
        sql = sql.replace("?", f"@p{number}", 1)
    env = os.environ | {"E2E_SQL_TEXT": sql, "E2E_SQL_ARGS": json.dumps(args)}
    done = subprocess.run(["powershell", "-NoProfile", "-Command", SQL_SCRIPT], env=env, capture_output=True, encoding="utf-8")
    if done.returncode:
        raise RuntimeError(done.stderr.strip()[:400])
    return [tuple(row) for row in json.loads(done.stdout or "[]")]


def query(sql: str, *args):
    """Đọc database để đối chiếu với giao diện."""
    if SQL_CONNECTION:
        return sql_server(sql, args)
    with contextlib.closing(sqlite3.connect(WORK / "e2e.db", timeout=10)) as db:
        return db.execute(sql, args).fetchall()


def age_delivery(order_id, days: int):
    """Dời ngày giao hàng về trước, vì cấu hình không đổi được mốc 30 ngày của đánh giá."""
    if SQL_CONNECTION:
        sql_server("update Orders set DeliveredAt = dateadd(day, ?, DeliveredAt) where Id = ?", (-days, int(order_id)))
        return
    with contextlib.closing(sqlite3.connect(WORK / "e2e.db", timeout=10)) as db:
        db.execute("update Orders set DeliveredAt = datetime(DeliveredAt, ?) where Id = ?", (f"-{days} days", order_id))
        db.commit()


FONT = ImageFont.truetype("arial.ttf", 44)  # có đủ dấu tiếng Việt


def make_image(name: str, text: str, size=(600, 800), color="#7a5230") -> str:
    path = WORK / name
    image = Image.new("RGB", size, color)
    draw = ImageDraw.Draw(image)
    draw.rectangle((25, 25, size[0] - 25, size[1] - 25), outline="#f4d4a1", width=6)
    draw.multiline_text((60, size[1] // 3), text, fill="#faf5e9", font=FONT, spacing=14)
    image.save(path)
    return str(path)


def shot(page, name: str, full=False):
    page.screenshot(path=SHOTS / f"{name}.png", full_page=full)
    return f"{name}.png"


def case(case_id: str, requirement: str, title: str, expected: str):
    """Chạy ngay hàm được đánh dấu và ghi Đạt/Không đạt. Hàm trả về mô tả kết quả thật."""
    def run(function):
        started = time.time()
        row = {"id": case_id, "requirement": requirement, "title": title, "expected": expected, "shots": []}
        try:
            row["actual"] = function(row["shots"]) or expected
            row["passed"] = True
        except Exception as error:  # ghi lỗi rồi chạy tiếp ca sau
            row["actual"] = f"{type(error).__name__}: {str(error).splitlines()[0][:400]}"
            row["passed"] = False
            for number, page in enumerate(PAGES):
                with contextlib.suppress(Exception):
                    page.screenshot(path=WORK / f"loi-{case_id}-{number}.png", full_page=True)
        row["seconds"] = round(time.time() - started, 1)
        RESULTS.append(row)
        if not row["passed"] and os.environ.get("E2E_STOP_ON_FAIL"):
            raise SystemExit(f"{case_id}: {row['actual']}")
        print("ĐẠT      " if row["passed"] else "KHÔNG ĐẠT", case_id, title, "" if row["passed"] else f"→ {row['actual']}", flush=True)
        return function
    return run


def save_results(name: str):
    (WORK / name).write_text(json.dumps(RESULTS, ensure_ascii=False, indent=1), encoding="utf-8")
    failed = [r["id"] for r in RESULTS if not r["passed"]]
    print(f"{len(RESULTS) - len(failed)}/{len(RESULTS)} đạt", failed or "")
    return not failed
