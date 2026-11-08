# -*- coding: utf-8 -*-
"""shotbox 편집창 UX 개선안 v2 → 단일 HTML(진단 + 목업 13상태 + 규격 + 검수 반영)."""
import base64, io, os, re, html
from PIL import Image

SRC = os.path.expanduser(r"~\scratchpad\shotbox-test")
DOC = r"D:\dev\shotbox\docs\2026-11-08_편집창-UX-개선안.md"
REVIEW = r"D:\dev\shotbox\docs\2026-11-08_편집창-UX-개선안-크로스검수.md"
OUT = r"D:\dev\shotbox\docs\2026-11-08_편집창-UX-개선안-목업.html"


def uri(path, max_w=1600):
    im = Image.open(path).convert("RGB")
    if im.width > max_w: im = im.resize((max_w, int(im.height * max_w / im.width)), Image.LANCZOS)
    b = io.BytesIO(); im.save(b, "JPEG", quality=85); return "data:image/jpeg;base64," + base64.b64encode(b.getvalue()).decode()

def uri_png(path):
    with open(path, "rb") as f: return "data:image/png;base64," + base64.b64encode(f.read()).decode()

doc = open(DOC, encoding="utf-8").read()
review = open(REVIEW, encoding="utf-8").read() if os.path.exists(REVIEW) else ""

def md_inline(s):
    s = html.escape(s)
    s = re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", s)
    s = re.sub(r"`([^`]+)`", r"<code>\1</code>", s)
    s = re.sub(r"\[\[([^\]|]+)(?:\|[^\]]+)?\]\]", r"<i>\1</i>", s)
    return s

def md_table(block):
    rows = [r for r in block.splitlines() if r.strip().startswith("|")]
    if len(rows) < 2: return ""
    head = [c.strip() for c in rows[0].strip("|").split("|")]
    out = "<table><thead><tr>" + "".join(f"<th>{md_inline(c)}</th>" for c in head) + "</tr></thead><tbody>"
    for r in rows[2:]:
        cells = [c.strip() for c in r.strip("|").split("|")]
        out += "<tr>" + "".join(f"<td>{md_inline(c)}</td>" for c in cells) + "</tr>"
    return out + "</tbody></table>"

def section(src, title):
    m = re.search(r"^## [^\n]*" + re.escape(title) + r"[^\n]*\n(.*?)(?=^## |\Z)", src, re.S | re.M)
    return m.group(1) if m else ""

def md_blocks(s):
    out, buf, mode = [], [], None
    def flush():
        nonlocal buf, mode
        if not buf: return
        if mode == "table": out.append(md_table("\n".join(buf)))
        elif mode == "list": out.append("<ul>" + "".join(f"<li>{md_inline(l.strip()[2:])}</li>" for l in buf) + "</ul>")
        elif mode == "ol": out.append("<ol>" + "".join(f"<li>{md_inline(re.sub(r'^\d+\. ', '', l.strip()))}</li>" for l in buf) + "</ol>")
        elif mode == "code": out.append("<pre>" + html.escape("\n".join(buf)) + "</pre>")
        else: out.append("<p>" + md_inline(" ".join(l.strip() for l in buf)) + "</p>")
        buf, mode = [], None
    in_code = False
    for line in s.splitlines():
        if line.startswith("```"):
            if in_code: flush(); in_code = False
            else: flush(); in_code = True; mode = "code"
            continue
        if in_code: buf.append(line); continue
        if line.startswith("### "): flush(); out.append(f"<h4>{md_inline(line[4:])}</h4>"); continue
        if line.startswith("## "): flush(); out.append(f"<h3>{md_inline(line[3:])}</h3>"); continue
        if line.startswith("# "): flush(); out.append(f"<h3>{md_inline(line[2:])}</h3>"); continue
        if line.startswith("---"): flush(); continue
        if not line.strip(): flush(); continue
        if line.strip().startswith("|"): m = "table"
        elif line.strip().startswith("- "): m = "list"
        elif re.match(r"^\d+\. ", line.strip()): m = "ol"
        else: m = "p"
        if mode not in (None, m): flush()
        mode = m; buf.append(line)
    flush()
    return "".join(out)

# ── 아이콘(모두 Path, 1.5px 한 스트로크) ──
ICONS = {
    "rect": '<rect x="3" y="5" width="14" height="10" rx="2.5"/>',
    "line": '<path d="M4 16 L16 4"/>',
    "arrow": '<path d="M4 16 L15 5 M9 5 h6 v6"/>',
    "text": '<path d="M5 5 h10 M10 5 v10 M8 15 h4"/>',
    "mosaic": '<path d="M3 3h5v5H3zM12 3h5v5h-5zM3 12h5v5H3zM12 12h5v5h-5zM8 8h4v4H8z"/>',
    "number": '<circle cx="10" cy="10" r="7"/><path d="M8.5 8 L10.5 6.5 V13.5"/>',
    "crop": '<path d="M6 2v12h12 M2 6h12v12"/>',
    "undo": '<path d="M8 5 L4 9 L8 13 M4 9 h8 a4 4 0 0 1 0 8 h-2"/>',
    "redo": '<path d="M12 5 L16 9 L12 13 M16 9 h-8 a4 4 0 0 0 0 8 h2"/>',
    "trash": '<path d="M4 6h12 M8 6V4h4v2 M6 6l1 11h6l1-11"/>',
    "chev": '<path d="M6 8 l4 4 4-4"/>',
    "save": '<path d="M4 3h9l3 3v11H4z M7 3v5h6V3 M7 16v-5h6v5"/>',
    "copy": '<rect x="7" y="7" width="10" height="10" rx="1.5"/><path d="M3 13V4a1 1 0 0 1 1-1h9"/>',
    "help": '<circle cx="10" cy="10" r="7.5"/><path d="M8 8a2 2 0 1 1 3 1.7c-.8.5-1 1-1 1.8 M10 14.5v.1"/>',
    "up": '<path d="M5 12 l5-5 5 5"/>',
    "zoom": '<circle cx="9" cy="9" r="5.5"/><path d="M13 13 l4 4"/>',
}
def ico(name, size=20):
    return f'<svg class="ico" width="{size}" height="{size}" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">{ICONS[name]}</svg>'

TOOLS = [("rect", "둥근사각형", "R", True), ("line", "선", "L", False), ("arrow", "화살표", "A", False), ("text", "텍스트", "T", False), ("mosaic", "모자이크", "M", False), ("number", "번호", "N", False), ("crop", "크롭", "C", False)]
PAL = ["#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#AF52DE", "#FFFFFF", "#111111"]

def toolbar():
    tb = '<div class="tb">'
    tb += '<div class="left"><div class="grp">' + "".join(f'<button class="tbtn{" on" if on else ""}" title="{l} ({k})">{ico(i)}<span class="key">{k}</span></button>' for i, l, k, on in TOOLS) + "</div>"
    tb += '<div class="sep"></div>'
    # (가) 미리보기 + 팝오버
    tb += '<div class="grp popbtns"><button class="tbtn style" title="색 (우클릭 메뉴)"><span class="dot" style="background:#FF3B30"></span>' + ico("chev", 14) + '</button>'
    tb += '<button class="tbtn style" title="굵기 (휠)"><svg width="26" height="14" viewBox="0 0 26 14"><path d="M2 7 H24" stroke="#ddd" stroke-width="4" stroke-linecap="round"/></svg>' + ico("chev", 14) + '</button></div>'
    # (나) 상시 노출
    tb += '<div class="grp inline">' + "".join(f'<span class="sw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL) + '<span class="gap"></span>' + "".join(f'<span class="tk{" cur" if n=="보통" else ""}" title="굵기 {v}"><i style="height:{v}px"></i></span>' for n, v in (("가늘게", 2), ("보통", 4), ("굵게", 6))) + '</div>'
    tb += '<div class="sep"></div>'
    tb += '<div class="grp"><button class="tbtn" title="되돌리기 (Ctrl+Z)">' + ico("undo") + '<span class="key">⌃Z</span></button><button class="tbtn dis" title="다시 (Ctrl+Y)">' + ico("redo") + '<span class="key">⌃Y</span></button></div></div>'
    tb += '<div class="mid"></div>'
    tb += '<div class="right"><button class="tbtn size" title="배율">' + ico("zoom", 16) + '<span class="lbl">1000×600 · 100%</span>' + ico("chev", 14) + '</button>'
    tb += '<button class="btn2" title="저장 (Ctrl+S)">' + ico("save", 18) + '<span class="lbl">저장</span>' + ico("chev", 14) + '<span class="key">⌃S</span></button>'
    tb += '<button class="btn1" title="복사 후 닫기 (Enter)">' + ico("copy", 18) + '<span class="lbl">복사 후 닫기</span><span class="lbl2">복사</span><span class="kb">⏎</span></button></div>'
    return tb + "</div>"

mock_img = uri_png(os.path.join(SRC, "mock-capture.png"))
mock_dark = uri_png(os.path.join(SRC, "mock-capture-dark.png"))
cur_tb = uri(os.path.join(SRC, "current-toolbar.png"))

STATES = [("base", "기본(밝은 캡처)"), ("dark", "어두운 캡처"), ("sel", "요소 선택 중"), ("pop", "색·굵기 팝오버(가)"), ("inline", "색·굵기 상시 노출(나)"),
          ("save", "저장 ▾ 열림"), ("zoom", "배율 메뉴"), ("drawer", "서랍 열림"), ("confirm", "전환 보호"), ("fail", "복사 실패"), ("saved", "저장 완료"),
          ("narrow", "최소 폭 820"), ("textedit", "텍스트 편집 중"), ("help", "? 팝오버")]

def handles():
    return "".join(f'<circle cx="{x}" cy="{y}" r="5" fill="#fff" stroke="#2D7DFF" stroke-width="1.5"/>' for x in (243, 483, 723) for y in (91, 214, 337) if not (x == 483 and y == 214))

def mockup():
    return f"""
<div class="mockwrap">
<div class="statebar"><span>화면 상태:</span>{"".join(f'<button class="sb{" on" if i==0 else ""}" onclick="setState(\'{k}\',this)">{n}</button>' for i,(k,n) in enumerate(STATES))}</div>
<div class="win" id="win">
  <div class="titlebar"><span class="appico"></span><span>shotbox — 1000×600</span><span class="wbtns">—&nbsp;&nbsp;▢&nbsp;&nbsp;✕</span></div>
  {toolbar()}
  <div class="pop" id="pop">
    <div class="poprow">{"".join(f'<span class="sw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL)}</div>
    <div class="poprow thick"><span class="tk2"><i style="height:2px"></i>2</span><span class="tk2 cur"><i style="height:4px"></i>4</span><span class="tk2"><i style="height:6px"></i>6</span></div>
    <div class="pophint">캔버스 위 휠 = 굵기 · 우클릭 = 이 메뉴</div>
  </div>
  <div class="menu savemenu"><div class="mi">저장…<span class="mk">Ctrl+S</span></div><div class="mi">폴더 열기</div><div class="msep"></div><div class="mi chk">캡처 원본 자동 저장 (설정)<span class="mk">끔</span></div></div>
  <div class="menu zoommenu"><div class="mi chk">맞춤<span class="mk">Ctrl+0</span></div><div class="mi cur">100%<span class="mk">Ctrl+휠</span></div><div class="mi dim">200% (2차)</div></div>
  <div class="helppop">
    <b>버튼에 없는 단축키</b>
    <table><tr><td>휠 / 우클릭</td><td>굵기 / 색</td></tr><tr><td>클릭 / Ctrl+드래그</td><td>요소 선택 / 그 위에 새로 그리기</td></tr><tr><td>방향키 · Shift+방향키</td><td>1px · 10px 이동</td></tr><tr><td>Ctrl+휠 · Ctrl+0</td><td>배율 · 맞춤</td></tr><tr><td>Ctrl+H</td><td>최근 캡처 서랍</td></tr><tr><td>Esc</td><td>선택 해제 / 닫기</td></tr></table>
  </div>
  <div class="canvas">
    <div class="imgbox">
      <img class="light" src="{mock_img}" alt=""><img class="darkimg" src="{mock_dark}" alt="">
      <svg class="anno" viewBox="0 0 1000 600">
        <rect x="248" y="96" width="470" height="236" rx="6" fill="none" stroke="#FF3B30" stroke-width="4"/>
        <path d="M560 420 L820 330" stroke="#FF3B30" stroke-width="4" stroke-linecap="round"/><path d="M820 330 l-26 2 l10 -22 z" fill="#FF3B30"/>
        <g class="selonly"><rect x="243" y="91" width="480" height="246" fill="none" stroke="#2D7DFF" stroke-width="1.5" stroke-dasharray="5 4"/>{handles()}</g>
        <g><circle cx="300" cy="420" r="16" fill="#FF3B30" stroke="#fff" stroke-width="2"/><text x="300" y="427" text-anchor="middle" font-size="18" font-weight="700" fill="#fff" font-family="Segoe UI">1</text></g>
      </svg>
      <div class="band selonly"><span class="dot" style="background:#FF3B30"></span><span class="fsep"></span><svg width="22" height="12"><path d="M2 6H20" stroke="#ddd" stroke-width="4" stroke-linecap="round"/></svg><span class="fsep"></span><span class="fdel">{ico("trash",16)} 삭제<span class="key2">Del</span></span></div>
      <div class="textbox textonly">한글 텍스트 입력 중<span class="caret"></span></div>
      <div class="band textonly tb2"><span class="dot" style="background:#FF3B30"></span><span class="fsep"></span><span class="az">A−</span><span class="az">A+</span><span class="fsep"></span><span class="fdel">{ico("trash",16)} 삭제<span class="key2">Del</span></span></div>
    </div>
  </div>
  <div class="confirmbar"><span class="warn"></span>복사하지 않은 편집이 있습니다 — 다른 캡처로 바꾸면 사라집니다.<button class="cb1">바꾸기</button><button class="cb2">취소</button></div>
  <div class="drawer">
    <div class="handle">{ico("up",14)} 최근 캡처 <b>12</b> <span class="kb">Ctrl+H</span></div>
    <div class="thumbs">{"".join(f'<div class="th{" cur" if i==0 else " hov" if i==2 else ""}"><div class="thi" style="background:linear-gradient({30*i}deg,#3b4252,#1f232b)"></div><span>{14-i//3}:{(32-i*7)%60:02d}{" · 1000×600" if i==2 else ""}</span></div>' for i in range(9))}
      <div class="ctx"><div class="mi">폴더에서 보기</div><div class="mi">새 창으로 열기</div><div class="msep"></div><div class="mi red">삭제</div></div>
    </div>
  </div>
  <div class="status"><span id="stool">둥근사각형</span><span class="shint" id="shint">드래그로 그리기 · 요소 클릭=선택 · Ctrl+드래그=그 위에 새로</span><span class="smsg fail"><i></i>클립보드 복사 실패 — 다른 프로그램이 잠그고 있습니다</span><span class="smsg saved">저장: C:\\Users\\hsjeong\\Pictures\\shotbox\\shotbox_2026-11-08_171233.png</span><button class="qbtn" onclick="setState('help',this)">{ico("help",14)}</button></div>
</div>
<p class="cap" id="statecap">기본 상태. 툴바 한 줄(도구 7 · 색·굵기 · 되돌리기 · 크기·배율 · 저장 · 복사 후 닫기), 모든 버튼에 11px 단축키 글자, 아래 서랍 접힘, 상태줄은 현재 도구와 힌트 한 줄.</p>
</div>
<h3>버튼 상태 5종 (대비 확인용)</h3>
<div class="statesheet">{"".join(f'<div class="ss"><button class="tbtn {cls}">{ico("rect")}<span class="key">R</span></button><span>{n}</span></div>' for cls,n in (("","기본"),("hover","호버 8%"),("press","눌림 12%"),("on","선택 15%"),("dis","비활성 40%")))}<div class="ss"><button class="btn1">{ico("copy",18)}<span class="lbl">복사 후 닫기</span><span class="kb">⏎</span></button><span>주 버튼 #1A5FD0 + 흰 글자 5.85:1</span></div></div>
<p class="cap">단축키 글자 11px #B0B0B0: 기본 6.53:1 · 호버 5.09 · 선택 5.53(모두 AA 4.5:1 이상). 보조 글자 12px #9A9A9A 5.03:1.</p>"""

CAPS = {
 "base": "기본 상태. 툴바 한 줄(도구 7 · 색·굵기 · 되돌리기 · 크기·배율 · 저장 · 복사 후 닫기), 모든 버튼에 11px 단축키 글자, 아래 서랍 접힘, 상태줄은 현재 도구와 힌트 한 줄.",
 "dark": "어두운 캡처(터미널 #1E1E1E). 체커 없이 1px #6A6A6A 테두리만으로 이미지 경계가 보인다(캔버스 대비 3.22:1, 캡처 대비 3.08:1).",
 "sel": "요소 선택 중. 점선 테두리와 핸들 8개, 요소 위에 선택 도구 띠(색·굵기·삭제 Del). 툴바 도구 토글은 그대로이고 상태줄 힌트가 바뀐다.",
 "pop": "(가) 색·굵기 미리보기 버튼 + 팝오버. 색 8, 굵기 2/4/6 표시(입력 아님). 휠·우클릭 경로는 그대로.",
 "inline": "(나) 색 8 + 굵기 3 상시 노출. 1클릭이지만 툴바 최소 폭이 약 980px로 늘어난다. 검수 취합은 이쪽에 약간 기움.",
 "save": "저장 ▾ 드롭다운(공용 템플릿 대표). '캡처 원본 자동 저장'은 캡처 시점 원본 PNG를 저장하는 전역 설정이라는 뜻을 이름에 담았다.",
 "zoom": "크기·배율 버튼의 메뉴. 1차는 맞춤 / 100%(큰 이미지는 스크롤바). 200%는 2차.",
 "drawer": "최근 캡처 서랍 열림(96px). 현재 항목 파란 2px 테두리, 호버 항목에 시각·크기, 우클릭 메뉴(폴더에서 보기 · 새 창으로 열기 · 삭제).",
 "confirm": "전환 보호(P11). 주석이 있는 상태에서 다른 섬네일을 고르면 띠가 떠서 '바꾸기 / 취소'를 묻는다. 서랍 상태 기억보다 먼저 구현.",
 "fail": "상태줄 결과 메시지: 복사 실패는 빨간 점과 함께 다음 동작까지 머무른다. 창은 닫히지 않는다.",
 "saved": "상태줄 결과 메시지: 저장 경로를 4초간 보여 준 뒤 힌트로 돌아간다.",
 "narrow": "최소 폭 약 820px. 축약 1·2단계 적용: 크기·배율과 저장은 아이콘만, 주 버튼은 '복사 ⏎'.",
 "textedit": "텍스트 편집 중. IME 입력 상자(테두리 1px)와 선택 도구 띠에 글자 크기 A−/A+.",
 "help": "? 팝오버. 버튼에 없는 단축키만(휠·우클릭·Ctrl+드래그·방향키·Ctrl+휠·Ctrl+H·Esc).",
}

css = """
*{box-sizing:border-box}body{margin:0;font-family:'Malgun Gothic','Segoe UI',sans-serif;color:#222;background:#fafafa;line-height:1.55}
header{background:#1f2937;color:#fff;padding:22px 32px}header h1{margin:0 0 6px;font-size:22px}header p{margin:0;color:#cbd5e1;font-size:13px}
nav{display:flex;gap:4px;padding:0 32px;background:#fff;border-bottom:1px solid #e5e7eb;position:sticky;top:0;z-index:5}
nav button{border:0;background:none;padding:14px 16px;font:inherit;font-size:14px;cursor:pointer;border-bottom:3px solid transparent;color:#555}nav button.on{color:#111;border-color:#ef4444;font-weight:bold}
main{max-width:1240px;margin:0 auto;padding:24px 32px 80px}.tab{display:none}.tab.on{display:block}
h3{margin:30px 0 10px;font-size:17px;border-left:4px solid #ef4444;padding-left:10px}h4{margin:18px 0 6px;font-size:15px}
p.lead{font-size:15px;background:#fff;border:1px solid #e5e7eb;padding:14px 16px;border-radius:6px}
table{border-collapse:collapse;width:100%;background:#fff;font-size:13.5px;margin:8px 0}th,td{border:1px solid #e5e7eb;padding:7px 9px;vertical-align:top;text-align:left}th{background:#f3f4f6}
pre{background:#1f2937;color:#e5e7eb;padding:12px 14px;border-radius:6px;font-size:12.5px;overflow:auto}code{background:#f3f4f6;padding:1px 4px;border-radius:3px;font-size:12.5px}
img.shot{width:100%;border:1px solid #ddd;border-radius:4px}
/* ── 목업 ── */
.mockwrap{margin:10px 0 20px}.statebar{display:flex;flex-wrap:wrap;gap:6px;align-items:center;margin:0 0 10px;font-size:13px;color:#555}
.sb{border:1px solid #d1d5db;background:#fff;border-radius:16px;padding:4px 11px;font:inherit;font-size:12px;cursor:pointer}.sb.on{background:#111;color:#fff;border-color:#111}
.win{width:1100px;background:#202020;border:1px solid #444;border-radius:8px;overflow:hidden;color:#e6e6e6;font-family:'Segoe UI Variable','Segoe UI','Malgun Gothic',sans-serif;font-size:12px;position:relative;box-shadow:0 20px 50px rgba(0,0,0,.35);transition:width .15s}
.win.st-narrow{width:820px}.win.st-inline{width:1180px}
.titlebar{height:32px;display:flex;align-items:center;gap:8px;padding:0 12px;background:#202020;color:#cfcfcf;font-size:12px}.appico{width:16px;height:16px;border-radius:4px;background:linear-gradient(135deg,#1e5bd8,#0f2f73);display:inline-block}.wbtns{margin-left:auto;color:#999;letter-spacing:2px}
.tb{height:44px;display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;padding:0 12px;background:#2b2b2b;border-bottom:1px solid #3a3a3a;white-space:nowrap}.tb button{white-space:nowrap}.left,.right{display:flex;align-items:center;gap:2px}.grp{display:flex;gap:2px;align-items:center}.sep{width:1px;height:24px;background:#3a3a3a;margin:0 8px}
.tbtn{position:relative;width:36px;height:36px;border:0;border-radius:6px;background:transparent;color:#e6e6e6;display:flex;align-items:center;justify-content:center;cursor:pointer;font:inherit}
.tbtn:hover,.tbtn.hover{background:rgba(255,255,255,.08)}.tbtn.press{background:rgba(255,255,255,.12)}.tbtn.on{background:rgba(45,125,255,.15);color:#5c9bff}.tbtn.dis{opacity:.4}
.tbtn .key{position:absolute;right:3px;bottom:1px;font-size:11px;line-height:1;color:#b0b0b0;font-family:'Segoe UI'}.tbtn.on .key{color:#5c9bff}
.tbtn.style{width:auto;padding:0 6px 0 8px;gap:4px}.dot{width:16px;height:16px;border-radius:50%;display:inline-block;border:2px solid #fff3}
.tbtn.size{width:auto;padding:0 8px;font-size:12px;color:#bdbdbd;gap:4px;margin-right:6px}
.btn1{position:relative;height:32px;border:0;border-radius:6px;background:#1A5FD0;color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 12px;display:flex;align-items:center;gap:6px;cursor:pointer;margin-left:6px}.btn1:hover{background:#2a6fe0}
.btn2{position:relative;height:32px;border:1px solid #4a4a4a;border-radius:6px;background:#333;color:#e6e6e6;font:inherit;font-size:12.5px;padding:0 10px 0 10px;display:flex;align-items:center;gap:4px;cursor:pointer}
.btn2 .key{font-size:11px;color:#b0b0b0;margin-left:4px;font-family:'Segoe UI'}
.kb{background:rgba(255,255,255,.18);border-radius:3px;padding:0 5px;font-size:11px;font-family:'Segoe UI'}.lbl2{display:none}
.win.st-narrow .size .lbl,.win.st-narrow .btn2 .lbl,.win.st-narrow .btn2 .key,.win.st-narrow .btn1 .lbl{display:none}.win.st-narrow .btn1 .lbl2{display:inline}
.grp.inline{display:none;gap:4px}.win.st-inline .grp.inline{display:flex}.win.st-inline .grp.popbtns{display:none}
.sw{width:20px;height:20px;border-radius:50%;border:2px solid transparent;display:inline-block}.sw.cur{border-color:#fff}.gap{width:6px}
.tk{width:30px;height:28px;border-radius:5px;display:flex;align-items:center;justify-content:center}.tk i{display:block;width:18px;background:#ddd;border-radius:2px}.tk.cur{background:rgba(45,125,255,.15)}.tk.cur i{background:#5c9bff}
.canvas{height:520px;background:#1a1a1a;display:flex;align-items:center;justify-content:center;position:relative;overflow:hidden;transition:height .15s}
.win.st-drawer .imgbox,.win.st-confirm .imgbox{width:620px}
.imgbox{position:relative;width:780px;border:1px solid #6a6a6a;box-shadow:0 10px 30px rgba(0,0,0,.6)}.imgbox img{display:block;width:100%}.imgbox img.darkimg{display:none}.win.st-dark .imgbox img.darkimg{display:block}.win.st-dark .imgbox img.light{display:none}.win.st-dark .imgbox{box-shadow:none}
.anno{position:absolute;inset:0;width:100%;height:100%}
.selonly,.textonly{display:none}.win.st-sel .selonly{display:block}.win.st-sel .band.selonly{display:flex}.win.st-textedit .textonly{display:block}.win.st-textedit .band.textonly{display:flex}
.band{position:absolute;left:190px;top:40px;height:30px;background:#2b2b2b;border:1px solid #444;border-radius:6px;padding:0 8px;align-items:center;gap:8px;font-size:12px;box-shadow:0 6px 16px rgba(0,0,0,.5)}.band.tb2{left:60px;top:330px}.fsep{width:1px;height:16px;background:#444}.fdel{display:flex;align-items:center;gap:4px;color:#e6e6e6}.fdel .ico{color:#ff6b61}.key2{font-size:11px;color:#b0b0b0;margin-left:2px;font-family:'Segoe UI'}.az{padding:0 4px;font-weight:600}
.textbox{position:absolute;left:60px;top:372px;color:#FF3B30;font-weight:600;font-size:19px;border:1px solid #888;padding:1px 4px;background:rgba(0,0,0,.15)}.caret{display:inline-block;width:1px;height:18px;background:#FF3B30;margin-left:1px;vertical-align:-3px}
.pop{display:none;position:absolute;left:300px;top:82px;background:#2b2b2b;border:1px solid #444;border-radius:8px;padding:10px;box-shadow:0 10px 24px rgba(0,0,0,.5);z-index:3}.win.st-pop .pop{display:block}
.poprow{display:flex;gap:6px;align-items:center}.poprow .sw{width:22px;height:22px}.poprow.thick{margin-top:10px;gap:4px}.tk2{display:flex;align-items:center;gap:6px;padding:4px 8px;border-radius:5px;font-size:12px;color:#ddd}.tk2 i{display:block;width:26px;background:#ddd;border-radius:2px}.tk2.cur{background:rgba(45,125,255,.15);color:#5c9bff}.tk2.cur i{background:#5c9bff}
.pophint{margin-top:8px;font-size:12px;color:#9a9a9a}
.menu{display:none;position:absolute;background:#2b2b2b;border:1px solid #444;border-radius:8px;padding:6px;box-shadow:0 10px 24px rgba(0,0,0,.5);z-index:3;min-width:200px}.savemenu{right:168px;top:82px}.zoommenu{right:330px;top:82px}
.win.st-save .savemenu{display:block}.win.st-zoom .zoommenu{display:block}
.mi{display:flex;justify-content:space-between;gap:16px;padding:6px 10px;border-radius:5px;font-size:12px}.mi:hover{background:rgba(255,255,255,.08)}.mi.cur{background:rgba(45,125,255,.15);color:#5c9bff}.mi.dim{opacity:.4}.mi.red{color:#ff6b61}.mk{color:#b0b0b0;font-size:11px;font-family:'Segoe UI'}.msep{height:1px;background:#3a3a3a;margin:4px 2px}
.helppop{display:none;position:absolute;right:12px;bottom:30px;background:#2b2b2b;border:1px solid #444;border-radius:8px;padding:10px 12px;box-shadow:0 10px 24px rgba(0,0,0,.5);z-index:3;font-size:12px}.win.st-help .helppop{display:block}.helppop table{background:transparent;margin:6px 0 0;font-size:12px}.helppop td{border:0;padding:2px 8px 2px 0;color:#ddd}.helppop td:first-child{color:#b0b0b0;white-space:nowrap}
.confirmbar{display:none;position:relative;z-index:2;align-items:center;gap:10px;height:34px;padding:0 12px;background:#3a2f1a;border-top:1px solid #6b4f1a;color:#f5e6c8;font-size:12px}.win.st-confirm .confirmbar{display:flex}.warn{width:8px;height:8px;border-radius:50%;background:#ffb020;display:inline-block}.cb1,.cb2{height:24px;border-radius:5px;font:inherit;font-size:12px;padding:0 10px;cursor:pointer}.cb1{border:0;background:#1A5FD0;color:#fff;margin-left:auto}.cb2{border:1px solid #6b4f1a;background:transparent;color:#f5e6c8}
.drawer{background:#262626;border-top:1px solid #3a3a3a}.handle{height:24px;display:flex;align-items:center;gap:6px;padding:0 12px;color:#bdbdbd;font-size:12px;cursor:pointer}.handle b{color:#e6e6e6}
.thumbs{display:none;gap:6px;padding:6px 12px 10px;position:relative}.win.st-drawer .thumbs,.win.st-confirm .thumbs{display:flex}.win.st-drawer .canvas,.win.st-confirm .canvas{height:430px}.win.st-confirm .canvas{height:396px}
.th{width:96px}.thi{height:56px;border-radius:4px;border:2px solid transparent}.th.cur .thi{border-color:#2D7DFF}.th.hov .thi{border-color:#555}.th span{font-size:11px;color:#9a9a9a;white-space:nowrap}
.ctx{display:none;position:absolute;left:330px;top:14px;background:#2b2b2b;border:1px solid #444;border-radius:8px;padding:6px;box-shadow:0 10px 24px rgba(0,0,0,.5);min-width:150px}.win.st-drawer .ctx{display:block}
.status{height:24px;display:flex;align-items:center;gap:14px;padding:0 12px;background:#232323;border-top:1px solid #3a3a3a;color:#bdbdbd;font-size:12px}.shint{margin-left:auto;color:#9a9a9a}.qbtn{border:0;background:transparent;color:#9a9a9a;cursor:pointer;display:flex}
.smsg{display:none;margin-left:auto;align-items:center;gap:6px}.smsg.fail{color:#ffb4ae}.smsg.fail i{width:8px;height:8px;border-radius:50%;background:#ff3b30;display:inline-block}.smsg.saved{color:#bfe3c6}
.win.st-fail .smsg.fail,.win.st-saved .smsg.saved{display:flex}.win.st-fail .shint,.win.st-saved .shint{display:none}
p.cap{font-size:12.5px;color:#666;margin-top:8px}
.statesheet{display:flex;gap:18px;align-items:flex-end;background:#2b2b2b;padding:14px;border-radius:8px;width:max-content}.ss{display:flex;flex-direction:column;align-items:center;gap:6px;color:#bdbdbd;font-size:11.5px}
"""
js = """
function show(i){document.querySelectorAll('nav button').forEach((b,j)=>b.classList.toggle('on',i===j));document.querySelectorAll('.tab').forEach((t,j)=>t.classList.toggle('on',i===j));window.scrollTo(0,0)}
var CAPS=%s;
function setState(s,btn){var w=document.getElementById('win');w.className='win '+(s==='base'?'':'st-'+s);document.querySelectorAll('.sb').forEach(b=>b.classList.remove('on'));if(btn&&btn.classList.contains('sb'))btn.classList.add('on');
 document.getElementById('shint').textContent=(s==='sel'||s==='textedit')?'드래그 이동 · Delete 삭제 · Esc 해제':'드래그로 그리기 · 요소 클릭=선택 · Ctrl+드래그=그 위에 새로';
 document.getElementById('stool').textContent=s==='textedit'?'텍스트':'둥근사각형';
 document.getElementById('statecap').textContent=CAPS[s]||'';}
""" % __import__("json").dumps(CAPS, ensure_ascii=False)

tab1 = f"""<p class='lead'>사용자 평: 편집창이 디자인적으로, UX적으로 너무 구리다. 아래 그림이 현재 툴바(제목줄 + 두 줄)이고, 표가 원인 11가지다. P11은 크로스 검수에서 나온 것으로, 섬네일 클릭 한 번에 편집 중인 주석이 사라지는 기존 결함이다.</p>
<h3>지금 편집기의 툴바</h3><img class='shot' src='{cur_tb}' alt=''><p class='cap'>현재 구현(2026-11-08 16시 빌드).</p>
<h3>문제 11가지</h3>{md_blocks(section(doc, "지금 편집창의 문제"))}
<h3>설계 원칙</h3>{md_blocks(section(doc, "설계 원칙"))}"""

tab2 = f"""<p class='lead'>새 편집창 목업. 상단 툴바 한 줄에 도구·스타일·편집을 아이콘으로 두고, 모든 버튼에 단축키를 11px 글자로 항상 보인다. 오른쪽 끝 파란 버튼이 가장 짧은 흐름 "복사 후 닫기(Enter)"다. 섬네일은 아래 서랍으로 접혀 있고, 요소를 선택하면 그 위에 선택 도구 띠가 뜬다. 아래 버튼으로 14가지 상태를 바꿔 볼 수 있다. 색·굵기는 (가)팝오버와 (나)상시 노출 두 버전이 있다.</p>
{mockup()}
<h3>새 화면 구성 설명</h3>{md_blocks(section(doc, "새 화면 구성"))}"""

tab3 = f"""<h3>시각 규격</h3>{md_blocks(section(doc, "시각 규격"))}
<h3>동작 규칙 (바뀌는 것만)</h3>{md_blocks(section(doc, "동작 규칙"))}
<h3>구현 순서와 공수</h3>{md_blocks(section(doc, "구현 순서와 공수"))}
<h3>일부러 안 하는 것</h3>{md_blocks(section(doc, "일부러 안 하는 것"))}
<h3>사용자가 정할 것</h3>{md_blocks(section(doc, "사용자가 정할 것"))}"""

if review:
    head = review.split("## A.")[0]
    rest = review[len(head):]
    tab4 = f"<p class='lead'>Claude·Codex 크로스 검수(1차 독립 → 2차 교차 판정 → 취합, 약 20분). 판정은 부분 수정이고 21건 중 18건을 v2에 반영했다. 아래는 취합 원문이다.</p>{md_blocks(head)}{md_blocks(rest)}"
else:
    tab4 = "<p class='lead'>크로스 검수 결과 없음.</p>"

page = f"""<!DOCTYPE html><html lang="ko"><head><meta charset="utf-8"><title>shotbox 편집창 디자인·UX 개선안</title><style>{css}</style></head><body>
<header><h1>shotbox 편집창 디자인·UX 개선안 (v2)</h1><p>2026-11-08 · 초안 → Claude·Codex 크로스 검수(21건) → v2 · 목업 14상태 · 원문 md: docs/2026-11-08_편집창-UX-개선안.md</p></header>
<nav><button class="on" onclick="show(0)">1. 무엇이 구린가</button><button onclick="show(1)">2. 개선안 목업</button><button onclick="show(2)">3. 규격·동작·공수</button><button onclick="show(3)">4. 크로스 검수 결과</button></nav>
<main><div class="tab on">{tab1}</div><div class="tab">{tab2}</div><div class="tab">{tab3}</div><div class="tab">{tab4}</div></main>
<script>{js}</script></body></html>"""
open(OUT, "w", encoding="utf-8").write(page)
print(OUT, round(os.path.getsize(OUT) / 1024), "KB")
