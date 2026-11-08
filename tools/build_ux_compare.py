# -*- coding: utf-8 -*-
"""편집창 UX 개선안 5안 비교(A~E) + Codex 참고안 → 단일 HTML. 맥 제품 수준의 마감을 공통 언어로 둔다."""
import base64, io, os, re, html
from PIL import Image

SRC = os.path.expanduser(r"~\scratchpad\shotbox-test")
CODEX = os.path.expanduser(r"~\scratchpad\codex-ux")
OUT = r"D:\dev\shotbox\docs\2026-11-08_편집창-UX-개선안-5안-비교.html"
CANVAS = "#58595C"; STRIP = "#454954"


def uri(path, max_w=1600):
    im = Image.open(path).convert("RGB")
    if im.width > max_w: im = im.resize((max_w, int(im.height * max_w / im.width)), Image.LANCZOS)
    b = io.BytesIO(); im.save(b, "JPEG", quality=86); return "data:image/jpeg;base64," + base64.b64encode(b.getvalue()).decode()

def uri_png(path):
    with open(path, "rb") as f: return "data:image/png;base64," + base64.b64encode(f.read()).decode()

def md_inline(s):
    s = html.escape(s); s = re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", s); s = re.sub(r"`([^`]+)`", r"<code>\1</code>", s); return s

def md_blocks(s):
    out, buf, mode = [], [], None
    def flush():
        nonlocal buf, mode
        if not buf: return
        if mode == "table":
            rows = [r for r in buf if r.strip().startswith("|")]
            if len(rows) >= 2:
                head = [c.strip() for c in rows[0].strip("|").split("|")]
                h = "<table><thead><tr>" + "".join(f"<th>{md_inline(c)}</th>" for c in head) + "</tr></thead><tbody>"
                for r in rows[2:]: h += "<tr>" + "".join(f"<td>{md_inline(c.strip())}</td>" for c in r.strip("|").split("|")) + "</tr>"
                out.append(h + "</tbody></table>")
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
        if re.match(r"^#{1,3} ", line): flush(); lvl = len(line.split(" ")[0]); out.append(f"<h{min(lvl+2,5)}>{md_inline(line[lvl+1:])}</h{min(lvl+2,5)}>"); continue
        if not line.strip(): flush(); continue
        m = "table" if line.strip().startswith("|") else "list" if line.strip().startswith("- ") else "ol" if re.match(r"^\d+\. ", line.strip()) else "p"
        if mode not in (None, m): flush()
        mode = m; buf.append(line)
    flush()
    return "".join(out)

ICONS = {
    "rect": '<rect x="3" y="5" width="14" height="10" rx="2.5"/>', "line": '<path d="M4 16 L16 4"/>', "arrow": '<path d="M4 16 L15 5 M9 5 h6 v6"/>',
    "text": '<path d="M5 5 h10 M10 5 v10 M8 15 h4"/>', "mosaic": '<rect x="2.5" y="2.5" width="15" height="15" rx="1.5"/><path d="M2.5 7.5h15M2.5 12.5h15M7.5 2.5v15M12.5 2.5v15" stroke-width="1"/><path d="M2.5 2.5h5v5h-5zM12.5 2.5h5v5h-5zM7.5 7.5h5v5h-5zM2.5 12.5h5v5h-5zM12.5 12.5h5v5h-5z" fill="currentColor" stroke="none" opacity=".55"/>',
    "number": '<circle cx="10" cy="10" r="7"/><path d="M8.5 8 L10.5 6.5 V13.5"/>', "crop": '<path d="M6 2v12h12 M2 6h12v12"/>',
    "undo": '<path d="M8 5 L4 9 L8 13 M4 9 h8 a4 4 0 0 1 0 8 h-2"/>', "redo": '<path d="M12 5 L16 9 L12 13 M16 9 h-8 a4 4 0 0 0 0 8 h2"/>',
    "trash": '<path d="M4 6h12 M8 6V4h4v2 M6 6l1 11h6l1-11"/>', "chev": '<path d="M6 8 l4 4 4-4"/>', "save": '<path d="M4 3h9l3 3v11H4z M7 3v5h6V3 M7 16v-5h6v5"/>',
    "copy": '<rect x="7" y="7" width="10" height="10" rx="1.5"/><path d="M3 13V4a1 1 0 0 1 1-1h9"/>', "help": '<circle cx="10" cy="10" r="7.5"/><path d="M8 8a2 2 0 1 1 3 1.7c-.8.5-1 1-1 1.8 M10 14.5v.1"/>',
    "panel": '<rect x="3" y="4" width="14" height="12" rx="1.5"/><path d="M12 4v12"/>', "zoom": '<circle cx="9" cy="9" r="5.5"/><path d="M13 13 l4 4"/>', "gear": '<circle cx="10" cy="10" r="2.5"/><path d="M10 2.5v2.2M10 15.3v2.2M2.5 10h2.2M15.3 10h2.2M4.7 4.7l1.6 1.6M13.7 13.7l1.6 1.6M4.7 15.3l1.6-1.6M13.7 6.3l1.6-1.6"/>', "left": '<path d="M12 5 l-5 5 5 5"/>', "right": '<path d="M8 5 l5 5-5 5"/>', "clock": '<circle cx="10" cy="10" r="7"/><path d="M10 6v4l3 2"/>',
}
def ico(n, s=20, sw=1.5): return f'<svg width="{s}" height="{s}" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="{sw}" stroke-linecap="round" stroke-linejoin="round">{ICONS[n]}</svg>'
TOOLS = [("rect", "둥근사각형", "R"), ("line", "선", "L"), ("arrow", "화살표", "A"), ("text", "텍스트", "T"), ("mosaic", "모자이크", "M"), ("number", "번호", "N"), ("crop", "크롭", "C")]
PAL = ["#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#AF52DE", "#FFFFFF", "#111111"]
mock_img = uri_png(os.path.join(SRC, "mock-capture.png"))

ANNO = '''<svg class="anno" viewBox="0 0 1000 600"><rect x="248" y="96" width="470" height="236" rx="6" fill="none" stroke="#FF3B30" stroke-width="4"/><path d="M560 420 L820 330" stroke="#FF3B30" stroke-width="4" stroke-linecap="round"/><path d="M820 330 l-26 2 l10 -22 z" fill="#FF3B30"/><circle cx="300" cy="420" r="16" fill="#FF3B30" stroke="#fff" stroke-width="2"/><text x="300" y="427" text-anchor="middle" font-size="18" font-weight="700" fill="#fff" font-family="Segoe UI">1</text></svg>'''
SEL = '<svg class="anno" viewBox="0 0 1000 600"><rect x="243" y="91" width="480" height="246" fill="none" stroke="#2D7DFF" stroke-width="1.5" stroke-dasharray="5 4"/>' + "".join(f'<circle cx="{x}" cy="{y}" r="5" fill="#fff" stroke="#2D7DFF" stroke-width="1.5"/>' for x in (243,483,723) for y in (91,214,337) if not (x==483 and y==214)) + '</svg>'
def imgcard(width=760, sel=False, radius=8):
    return f'<div class="imgbox" style="width:{width}px;border-radius:{radius}px"><img src="{mock_img}" alt="">{ANNO}{SEL if sel else ""}</div>'
def thumbs_row(n=9, cls="th"):
    return "".join(f'<div class="{cls}{" cur" if i==0 else ""}" style="background:linear-gradient({30*i}deg,#3b4252,#1f232b)"></div>' for i in range(n))
TRAFFIC = '<span class="tl"><i style="background:#ff5f57"></i><i style="background:#febc2e"></i><i style="background:#28c840"></i></span>'

# ── 안 A: Fluent 미니멀 (한 줄 툴바 + 접힘 서랍) — v2 목업을 중간 회색 캔버스로 재현 ──
def plan_a():
    tools = "".join(f'<button class="ab{" on" if i==0 else ""}">{ico(k)}<span class="ak">{key}</span></button>' for i,(k,l,key) in enumerate(TOOLS))
    return f'''
<div class="win wina">
  <div class="atitle"><span class="appico"></span><span>shotbox — 1000×600</span><span class="wbtns">—&nbsp;&nbsp;▢&nbsp;&nbsp;✕</span></div>
  <div class="atb"><div class="l">{tools}<span class="asep"></span><button class="ab w"><span class="dot" style="background:#FF3B30"></span>{ico("chev",14)}</button><button class="ab w"><svg width="26" height="14"><path d="M2 7H24" stroke="#ddd" stroke-width="4" stroke-linecap="round"/></svg>{ico("chev",14)}</button></div>
  <div class="r"><button class="abtn2">{ico("copy",18)} 복사<span class="ak2">⌃C</span></button><button class="abtn2">{ico("save",18)} 저장<span class="ak2">⌃S</span></button><button class="abtn2">{ico("gear",18)} 설정</button></div></div>
  <div class="acanvas">{imgcard(740, radius=6)}</div>
  <div class="astrip"><span class="arr">{ico("left",14)}</span>{thumbs_row(10,"ath")}<span class="arr">{ico("right",14)}</span></div>
  <div class="astatus"><span>1000×600 · 100%</span><span>둥근사각형</span><span class="sh">요소 클릭=선택 · Ctrl+드래그=새로 · 휠 굵기 · Ctrl+휠 배율 · 우클릭 색</span>{ico("help",14)}</div>
</div>'''

# ── 안 B: 라이트 글래스 (macOS 밝은 툴바 + 네이버 구조) ──
def plan_b():
    tools = "".join(f'<button class="bt{" on" if i==0 else ""}">{ico(k,22)}<span class="bl">{l}</span><span class="bk">{key}</span></button>' for i,(k,l,key) in enumerate(TOOLS))
    pal = "".join(f'<span class="bsw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL)
    return f'''
<div class="win winb">
  <div class="btitle">{TRAFFIC}<span class="bt-title">shotbox — 1000×600</span></div>
  <div class="btb">
    <div class="bseg">{tools}</div>
    <div class="bgrp"><div class="brow">{pal}</div><div class="brow">{"".join(f'<span class="btk{" cur" if v==4 else ""}"><i style="height:{v}px"></i></span>' for v in (2,4,6))}<span class="bhint">휠 · 우클릭</span></div></div>
    <div class="bmid"></div>
    <button class="bpill">{ico("copy",16)} 복사<span class="bk3">⌃C</span></button><button class="bpill">{ico("save",16)} 저장<span class="bk3">⌃S</span></button><button class="bpill">{ico("gear",16)} 설정</button>
  </div>
  <div class="bcanvas">{imgcard(740, radius=10)}</div>
  <div class="bstrip"><span class="barr">{ico("left",16)}</span>{thumbs_row(9,"bth")}<span class="barr">{ico("right",16)}</span></div>
  <div class="bstatus"><span>1000×600 · 100%</span><span>둥근사각형 · 요소 클릭=선택 · Ctrl+드래그=새로 · 휠 굵기 · Ctrl+휠 배율</span></div>
</div>'''

# ── 안 C: 작업대형 (좌측 레일 + 우측 인스펙터) ──
def plan_c():
    tools = "".join(f'<button class="ct{" on" if i==0 else ""}">{ico(k,22)}<span class="ck">{key}</span></button>' for i,(k,l,key) in enumerate(TOOLS))
    pal = "".join(f'<span class="csw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL)
    thumbs = "".join(f'<div class="cth{" cur" if i==0 else ""}"><div class="cthi" style="background:linear-gradient({30*i}deg,#3b4252,#1f232b)"></div><div class="ctht">{14-i//3}:{(32-i*7)%60:02d}<br><span>1000×600</span></div></div>' for i in range(5))
    return f'''
<div class="win winc">
  <div class="ctitle"><span class="appico"></span><span>shotbox — 1000×600</span><span class="wbtns">—&nbsp;&nbsp;▢&nbsp;&nbsp;✕</span></div>
  <div class="ccmd"><span class="cmid"></span><button class="ctb">{ico("panel",16)} 속성 <span class="ck2">F4</span></button><button class="ctb">{ico("copy",16)} 복사 <span class="ck2">⌃C</span></button><button class="ctb">{ico("save",16)} 저장 <span class="ck2">⌃S</span></button><button class="ctb">{ico("gear",16)} 설정</button></div>
  <div class="cbody">
    <div class="crail">{tools}</div>
    <div class="ccanvas">{imgcard(620, sel=True)}</div>
    <div class="cpanel">
      <div class="csec"><div class="ch">선택: 둥근사각형</div><div class="cinfo">위치 248, 96 · 크기 470×236</div><button class="cdel">{ico("trash",14)} 삭제 <span class="ck2">Del</span></button></div>
      <div class="csec"><div class="ch">색 <span class="chk">우클릭</span></div><div class="cpal">{pal}</div></div>
      <div class="csec"><div class="ch">굵기 <span class="chk">휠</span></div><div class="cthick">{"".join(f'<span class="ctk{" cur" if v==4 else ""}"><i style="height:{v}px"></i>{v}</span>' for v in (2,4,6))}</div></div>
      <div class="csec"><div class="ch">텍스트</div><div class="cinfo">글자 크기 <b>24</b> <span class="caz">A−</span><span class="caz">A+</span></div></div>
      <div class="csec grow"></div>
    </div>
  </div>
  <div class="cstrip"><span class="carr">{ico("left",14)}</span>{thumbs_row(10,"cth2")}<span class="carr">{ico("right",14)}</span></div>
  <div class="cstatus"><span>1000×600 · 100%</span><span>드래그 이동 · 핸들 크기 · Delete 삭제 · Esc 해제</span>{ico("help",14)}</div>
</div>'''

# ── 안 D: 플로팅 팔레트 (캔버스 전면 + 떠 있는 캡슐들) ──
def plan_d():
    tools = "".join(f'<button class="dt{" on" if i==0 else ""}">{ico(k,20)}<span class="dk">{key}</span></button>' for i,(k,l,key) in enumerate(TOOLS))
    pal = "".join(f'<span class="dsw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL)
    return f'''
<div class="win wind">
  <div class="dtitle">{TRAFFIC}<span>shotbox — 1000×600</span></div>
  <div class="dcanvas">
    {imgcard(820, radius=10)}
    <div class="dpalette">{tools}</div>
    <div class="dstyle"><span class="dsl">색</span>{pal}<span class="dsep2"></span><span class="dsl">굵기</span>{"".join(f'<span class="dtk{" cur" if v==4 else ""}"><i style="height:{v}px"></i></span>' for v in (2,4,6))}<span class="dhint">휠 · 우클릭</span></div>
    <div class="dactions"><button class="dpill">{ico("copy",15)} 복사<span class="dk2">⌃C</span></button><button class="dpill">{ico("save",15)} 저장<span class="dk2">⌃S</span></button><button class="dpill">{ico("gear",15)} 설정</button></div>
    <div class="dtray"><span class="darr">{ico("left",14)}</span>{thumbs_row(8,"dth")}<span class="darr">{ico("right",14)}</span></div>
    <div class="dstatus"><span class="dres">1000×600 · 100%</span>둥근사각형 · 요소 클릭=선택 · Ctrl+드래그=새로 · Ctrl+휠 배율 <span class="dq">?</span></div>
  </div>
</div>'''

# ── 안 E: 통합 툴바 (제목줄과 툴바를 합친 macOS unified toolbar) ──
def plan_e():
    tools = "".join(f'<button class="et{" on" if i==0 else ""}">{ico(k,19)}<span class="ek">{key}</span></button>' for i,(k,l,key) in enumerate(TOOLS))
    pal = "".join(f'<span class="esw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL)
    return f'''
<div class="win wine">
  <div class="eunified">
    <div class="erow1">{TRAFFIC}<span class="ettl">shotbox</span><span class="esub">1000×600 · 100%</span><span class="emid"></span><button class="epill">{ico("copy",15)} 복사<span class="ek2">⌃C</span></button><button class="epill">{ico("save",15)} 저장<span class="ek2">⌃S</span></button><button class="epill">{ico("gear",15)} 설정</button></div>
    <div class="erow2"><div class="eseg">{tools}</div><span class="emid"></span><div class="estyle"><span class="ecur" style="background:#FF3B30"></span>{pal}<span class="esep"></span>{"".join(f'<span class="etk{" cur" if v==4 else ""}"><i style="height:{v}px"></i></span>' for v in (2,4,6))}</div></div>
  </div>
  <div class="ecanvas">{imgcard(760, radius=12)}</div>
  <div class="equick"><span class="earr">{ico("left",14)}</span>{thumbs_row(9,"eth")}<span class="earr">{ico("right",14)}</span><span class="emid"></span><span class="ehint">둥근사각형 · 요소 클릭=선택 · Ctrl+휠 배율</span></div>
</div>'''

codex_md = os.path.join(CODEX, "codex_proposal.md"); codex_png = os.path.join(CODEX, "codex_mockup.png")
has_codex = os.path.exists(codex_md)
codex_text = open(codex_md, encoding="utf-8").read() if has_codex else ""
codex_img = uri(codex_png, 1500) if os.path.exists(codex_png) else None
naver_img = uri(os.path.join(SRC, "naver-capture-ui.png"), 1100)

css = f"""
*{{box-sizing:border-box}}body{{margin:0;font-family:'Malgun Gothic','Segoe UI',sans-serif;color:#222;background:#fafafa;line-height:1.55}}
header{{background:#1f2937;color:#fff;padding:22px 32px}}header h1{{margin:0 0 6px;font-size:22px}}header p{{margin:0;color:#cbd5e1;font-size:13px}}
nav{{display:flex;gap:4px;padding:0 32px;background:#fff;border-bottom:1px solid #e5e7eb;position:sticky;top:0;z-index:5;flex-wrap:wrap}}nav button{{border:0;background:none;padding:14px 14px;font:inherit;font-size:14px;cursor:pointer;border-bottom:3px solid transparent;color:#555}}nav button.on{{color:#111;border-color:#ef4444;font-weight:bold}}
main{{max-width:1240px;margin:0 auto;padding:24px 32px 80px}}.tab{{display:none}}.tab.on{{display:block}}
h3{{margin:30px 0 10px;font-size:17px;border-left:4px solid #ef4444;padding-left:10px}}h4{{margin:18px 0 6px;font-size:15px}}
p.lead{{font-size:15px;background:#fff;border:1px solid #e5e7eb;padding:14px 16px;border-radius:6px}}p.cap{{font-size:12.5px;color:#666;margin-top:8px}}
table{{border-collapse:collapse;width:100%;background:#fff;font-size:13.5px;margin:8px 0}}th,td{{border:1px solid #e5e7eb;padding:7px 9px;vertical-align:top;text-align:left}}th{{background:#f3f4f6}}
img.shot{{width:100%;border:1px solid #ddd;border-radius:4px}}pre{{background:#1f2937;color:#e5e7eb;padding:12px 14px;border-radius:6px;font-size:12.5px;overflow:auto}}code{{background:#f3f4f6;padding:1px 4px;border-radius:3px;font-size:12.5px}}
.win{{width:1100px;border-radius:12px;overflow:hidden;font-family:'Segoe UI Variable','Segoe UI','Malgun Gothic',sans-serif;font-size:12px;position:relative;box-shadow:0 24px 60px rgba(0,0,0,.35);margin:10px 0;border:1px solid rgba(0,0,0,.25)}}
.imgbox{{position:relative;overflow:hidden;box-shadow:0 18px 40px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.08)}}.imgbox img{{display:block;width:100%}}.anno{{position:absolute;inset:0;width:100%;height:100%}}
.tl{{display:inline-flex;gap:7px;margin-right:12px}}.tl i{{width:12px;height:12px;border-radius:50%;display:inline-block}}
.appico{{width:16px;height:16px;border-radius:4px;background:linear-gradient(135deg,#1e5bd8,#0f2f73);display:inline-block}}.wbtns{{margin-left:auto;color:#999;letter-spacing:2px}}.kb{{background:rgba(255,255,255,.18);border-radius:3px;padding:0 5px;font-size:11px;font-family:'Segoe UI'}}.dot{{width:16px;height:16px;border-radius:4px;display:inline-block;border:2px solid #fff3}}
/* A */
.wina{{background:#202020;color:#e6e6e6}}.atitle{{height:32px;display:flex;align-items:center;gap:8px;padding:0 12px;color:#cfcfcf}}
.atb{{height:44px;display:flex;align-items:center;padding:0 12px;background:#2b2b2b;border-bottom:1px solid #3a3a3a}}.atb .l,.atb .r{{display:flex;align-items:center;gap:2px}}.atb .r{{margin-left:auto}}.asep{{width:1px;height:24px;background:#3a3a3a;margin:0 8px}}
.ab{{position:relative;width:36px;height:36px;border:0;border-radius:6px;background:transparent;color:#e6e6e6;display:flex;align-items:center;justify-content:center;gap:3px;cursor:pointer}}.ab>svg:first-child{{margin:0 5px 5px 0}}.ab.w>svg:first-child{{margin:0}}.ab.w{{width:auto;padding:0 8px}}.ab.on{{background:rgba(45,125,255,.15);color:#5c9bff}}.ab.dis{{opacity:.4}}.ab.sz{{color:#bdbdbd;font-size:12px;margin-right:6px}}
.ak{{position:absolute;right:3px;bottom:1px;font-size:11px;color:#b0b0b0;font-family:'Segoe UI'}}.ab.on .ak{{color:#5c9bff}}.ak2{{font-size:11px;color:#b0b0b0;margin-left:4px}}
.abtn1{{height:32px;border:0;border-radius:6px;background:#1A5FD0;color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 12px;display:flex;align-items:center;gap:6px;margin-left:6px}}.abtn2{{height:32px;border:1px solid #4a4a4a;border-radius:6px;background:#333;color:#e6e6e6;font:inherit;font-size:12.5px;padding:0 10px;display:flex;align-items:center;gap:4px}}
.acanvas{{height:430px;background:{CANVAS};display:flex;align-items:center;justify-content:center;overflow:hidden}}.astrip{{height:74px;display:flex;align-items:center;gap:6px;padding:0 10px;background:#262626;border-top:1px solid #3a3a3a}}.ath{{width:84px;height:54px;border-radius:5px;flex:none}}.ath.cur{{box-shadow:0 0 0 2px #262626,0 0 0 4px #2D7DFF}}.arr{{color:#9a9a9a;display:flex;padding:0 2px}}.astatus{{height:24px;display:flex;align-items:center;gap:14px;padding:0 12px;background:#232323;border-top:1px solid #3a3a3a;color:#bdbdbd}}.sh{{margin-left:auto;color:#9a9a9a}}
/* B 라이트 글래스 */
.winb{{background:#ECEDEF;color:#1d1d1f;width:1200px}}.winb button{{white-space:nowrap}}.btitle{{height:30px;display:flex;align-items:center;padding:0 12px;background:linear-gradient(#F7F7F8,#ECEDEF);font-size:12px;color:#555}}.bt-title{{font-weight:600;color:#333}}
.btb{{height:70px;display:flex;align-items:center;gap:8px;white-space:nowrap;padding:0 12px;background:rgba(246,246,248,.92);border-bottom:1px solid #d9d9dc;backdrop-filter:blur(12px)}}
.bseg{{display:flex;gap:2px;background:#dfe0e4;border-radius:10px;padding:3px}}.bt{{position:relative;width:64px;height:52px;white-space:nowrap;padding:0 8px 8px 0;border:0;border-radius:8px;background:transparent;color:#333;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:2px;cursor:pointer;font:inherit}}.bt.on{{background:#fff;box-shadow:0 1px 3px rgba(0,0,0,.18);color:#0a60d8}}.bl{{font-size:10.5px;letter-spacing:-.2px}}.bk{{position:absolute;right:4px;bottom:0;font-size:10px;color:#6b6b70;font-family:'Segoe UI'}}.bt.on .bk{{color:#0a60d8}}
.bgrp{{display:flex;flex-direction:column;gap:6px}}.brow{{display:flex;gap:5px;align-items:center}}.bsw{{width:18px;height:18px;border-radius:5px;box-shadow:inset 0 0 0 1px rgba(0,0,0,.15);display:inline-block}}.bsw.cur{{box-shadow:0 0 0 2px #fff,0 0 0 4px #0a60d8}}.btk{{width:30px;height:20px;border-radius:5px;display:flex;align-items:center;justify-content:center}}.btk i{{display:block;width:18px;background:#333;border-radius:2px}}.btk.cur{{background:#fff;box-shadow:0 1px 3px rgba(0,0,0,.18)}}.bhint{{display:none}}
.bseg2{{display:flex;gap:2px;background:#dfe0e4;border-radius:10px;padding:3px}}.bi2{{position:relative;width:40px;height:34px;border:0;border-radius:8px;background:transparent;color:#333;display:flex;align-items:center;justify-content:center}}.bi2.dis{{opacity:.35}}.bi2 .bk{{right:3px;bottom:1px}}
.bmid{{flex:1}}.bpill{{height:32px;border:1px solid #d0d0d5;border-radius:16px;background:#fff;color:#333;font:inherit;font-size:11.5px;padding:0 10px;display:flex;align-items:center;gap:5px}}.bk3{{font-size:10.5px;color:#6b6b70;margin-left:4px;font-family:'Segoe UI'}}
.bprimary{{height:32px;border:0;border-radius:16px;background:linear-gradient(#2f7cf6,#0a60d8);color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 14px;display:flex;align-items:center;gap:6px;box-shadow:0 1px 3px rgba(10,96,216,.4)}}.bk4{{background:rgba(255,255,255,.22);border-radius:8px;padding:0 6px;font-size:11px;margin-left:2px}}
.bcanvas{{height:440px;background:{CANVAS};display:flex;align-items:center;justify-content:center;overflow:hidden}}
.bstrip{{height:76px;background:#F3F3F5;border-top:1px solid #d9d9dc;display:flex;align-items:center;gap:8px;padding:0 12px}}.barr{{color:#777;display:flex;padding:0 2px}}.bth{{width:84px;height:54px;border-radius:7px;box-shadow:0 1px 3px rgba(0,0,0,.2)}}.bth.cur{{box-shadow:0 0 0 2px #fff,0 0 0 4px #0a60d8}}
.bstatus{{height:26px;display:flex;align-items:center;padding:0 12px;background:#ECEDEF;color:#555;font-size:11.5px;gap:14px;border-top:1px solid #d9d9dc}}.bz{{margin-left:auto;letter-spacing:1px}}
/* C */
.winc{{background:#202020;color:#e6e6e6}}.ctitle{{height:32px;display:flex;align-items:center;gap:8px;padding:0 12px;color:#cfcfcf}}
.ccmd{{height:40px;display:flex;align-items:center;gap:6px;padding:0 10px;background:#2b2b2b;border-bottom:1px solid #3a3a3a}}.cmid{{flex:1}}.ctb{{height:30px;border:1px solid #4a4a4a;border-radius:6px;background:#333;color:#e6e6e6;font:inherit;font-size:12px;padding:0 10px;display:flex;align-items:center;gap:5px}}.ck2{{font-size:11px;color:#b0b0b0;font-family:'Segoe UI'}}
.cprimary{{height:30px;border:0;border-radius:6px;background:#1A5FD0;color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 12px;display:flex;align-items:center;gap:6px;margin-left:6px}}
.cbody{{display:flex;height:430px}}.cstrip{{height:74px;display:flex;align-items:center;gap:6px;padding:0 10px;background:#262626;border-top:1px solid #3a3a3a}}.cth2{{width:84px;height:54px;border-radius:5px;flex:none}}.cth2.cur{{box-shadow:0 0 0 2px #262626,0 0 0 4px #2D7DFF}}.carr{{color:#9a9a9a;display:flex}}.crail{{width:52px;background:#2b2b2b;border-right:1px solid #3a3a3a;display:flex;flex-direction:column;align-items:center;padding:6px 0;gap:2px}}.cfill{{flex:1}}
.ct{{position:relative;width:42px;height:42px;border:0;border-radius:8px;background:transparent;color:#e6e6e6;display:flex;align-items:center;justify-content:center}}.ct>svg{{margin:0 6px 6px 0}}.ct.on{{background:rgba(45,125,255,.15);color:#5c9bff}}.ct.dis{{opacity:.4}}.ck{{position:absolute;right:4px;bottom:2px;font-size:11px;color:#b0b0b0;font-family:'Segoe UI'}}.ct.on .ck{{color:#5c9bff}}
.ccanvas{{flex:1;background:{CANVAS};display:flex;align-items:center;justify-content:center;overflow:hidden}}
.cpanel{{width:232px;background:#262626;border-left:1px solid #3a3a3a;display:flex;flex-direction:column;overflow:hidden}}.csec{{padding:10px 12px;border-bottom:1px solid #3a3a3a}}.csec.grow{{flex:1}}.ch{{font-size:12px;color:#e6e6e6;font-weight:600;display:flex;justify-content:space-between;margin-bottom:6px}}.chk{{font-weight:400;color:#b0b0b0;font-size:11px;font-family:'Segoe UI'}}.cinfo{{font-size:11.5px;color:#9a9a9a;display:flex;align-items:center;gap:6px}}
.cdel{{margin-top:8px;height:26px;border:1px solid #4a4a4a;border-radius:6px;background:#333;color:#ffb4ae;font:inherit;font-size:11.5px;padding:0 8px;display:flex;align-items:center;gap:5px}}
.cpal{{display:grid;grid-template-columns:repeat(8,22px);gap:4px}}.csw{{width:22px;height:22px;border-radius:5px;border:2px solid transparent;display:inline-block}}.csw.cur{{border-color:#fff}}
.cthick{{display:flex;gap:6px}}.ctk{{flex:1;height:30px;border-radius:6px;display:flex;align-items:center;justify-content:center;gap:6px;font-size:11.5px;color:#ddd;background:#303030}}.ctk i{{display:block;width:22px;background:#ddd;border-radius:2px}}.ctk.cur{{background:rgba(45,125,255,.15);color:#5c9bff}}.ctk.cur i{{background:#5c9bff}}.caz{{padding:2px 6px;border-radius:4px;background:#333;color:#e6e6e6;font-weight:600}}
.cthumbs{{display:flex;flex-direction:column;gap:6px}}.cth{{display:flex;gap:8px;align-items:center}}.cthi{{width:72px;height:44px;border-radius:5px;border:2px solid transparent}}.cth.cur .cthi{{border-color:#2D7DFF}}.ctht{{font-size:11.5px;color:#cfcfcf;line-height:1.3}}.ctht span{{color:#8a8a8a}}
.cstatus{{height:24px;display:flex;align-items:center;gap:18px;padding:0 12px;background:#232323;border-top:1px solid #3a3a3a;color:#9a9a9a;font-size:12px}}.cstatus svg{{margin-left:auto}}
/* D 플로팅 팔레트 */
.wind{{background:{CANVAS};color:#f0f0f2}}.dtitle{{height:34px;display:flex;align-items:center;padding:0 14px;background:rgba(40,41,44,.85);color:#ddd;font-size:12px;backdrop-filter:blur(10px)}}
.dcanvas{{height:600px;position:relative;display:flex;align-items:center;justify-content:center;padding-left:40px}}
.dpalette{{position:absolute;left:16px;top:50%;transform:translateY(-50%);display:flex;flex-direction:column;gap:2px;padding:6px;border-radius:14px;background:rgba(32,33,36,.82);backdrop-filter:blur(14px);box-shadow:0 10px 30px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.08)}}
.dt{{position:relative;width:40px;height:40px;border:0;border-radius:10px;background:transparent;color:#f0f0f2;display:flex;align-items:center;justify-content:center}}.dt>svg{{margin:0 6px 6px 0}}.dt.on{{background:#2D7DFF;color:#fff;box-shadow:0 2px 8px rgba(45,125,255,.5)}}.dt.dis{{opacity:.35}}.dk{{position:absolute;right:4px;bottom:2px;font-size:10.5px;color:#c9c9cc;font-family:'Segoe UI'}}.dt.on .dk{{color:#fff}}.dsep{{height:1px;background:rgba(255,255,255,.12);margin:4px 6px}}
.dstyle{{position:absolute;left:50%;transform:translateX(-50%);top:14px;display:flex;align-items:center;gap:6px;padding:7px 12px;border-radius:999px;background:rgba(32,33,36,.82);backdrop-filter:blur(14px);box-shadow:0 10px 30px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.08)}}.dsl{{font-size:11px;color:#c9c9cc;margin-right:2px}}.dsw{{width:18px;height:18px;border-radius:5px;display:inline-block;box-shadow:inset 0 0 0 1px rgba(255,255,255,.15)}}.dsw.cur{{box-shadow:0 0 0 2px #202124,0 0 0 4px #fff}}.dsep2{{width:1px;height:18px;background:rgba(255,255,255,.15);margin:0 6px}}.dtk{{width:28px;height:22px;border-radius:6px;display:flex;align-items:center;justify-content:center}}.dtk i{{display:block;width:16px;background:#eee;border-radius:2px}}.dtk.cur{{background:#2D7DFF}}.dhint{{font-size:10.5px;color:#9a9a9e;margin-left:4px}}
.dactions{{position:absolute;right:16px;top:14px;display:flex;gap:6px}}.dpill{{height:32px;border:0;border-radius:999px;background:rgba(32,33,36,.82);backdrop-filter:blur(14px);color:#f0f0f2;font:inherit;font-size:12px;padding:0 12px;display:flex;align-items:center;gap:5px;box-shadow:0 10px 30px rgba(0,0,0,.35),0 0 0 1px rgba(255,255,255,.08)}}.dk2{{font-size:10.5px;color:#c9c9cc;margin-left:3px;font-family:'Segoe UI'}}
.dprimary{{height:32px;border:0;border-radius:999px;background:linear-gradient(#3b8bff,#1a5fd0);color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 14px;display:flex;align-items:center;gap:6px;box-shadow:0 8px 24px rgba(26,95,208,.5)}}.dk3{{background:rgba(255,255,255,.22);border-radius:8px;padding:0 6px;font-size:11px;margin-left:2px}}
.dtray{{position:absolute;left:50%;transform:translateX(-50%);bottom:40px;display:flex;align-items:center;gap:6px;padding:8px 12px;border-radius:14px;background:rgba(32,33,36,.82);backdrop-filter:blur(14px);box-shadow:0 10px 30px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.08)}}.dtl{{font-size:11px;color:#c9c9cc;display:flex;align-items:center;gap:4px;margin-right:4px}}.dth{{width:64px;height:40px;border-radius:6px}}.dth.cur{{box-shadow:0 0 0 2px #202124,0 0 0 4px #2D7DFF}}
.darr{{color:#c9c9cc;display:flex}}.dres{{position:absolute;left:14px;color:#e6e6e6}}.dstatus{{position:absolute;left:0;right:0;bottom:0;height:24px;display:flex;align-items:center;justify-content:center;gap:10px;background:rgba(32,33,36,.6);color:#c9c9cc;font-size:11.5px}}.dq{{border:1px solid #777;border-radius:50%;width:14px;height:14px;display:inline-flex;align-items:center;justify-content:center;font-size:10px}}
/* E 통합 툴바 */
.wine{{background:#1f2023;color:#f0f0f2}}.eunified{{background:linear-gradient(#34353a,#2a2b2f);border-bottom:1px solid #121214;box-shadow:0 1px 0 rgba(255,255,255,.06) inset}}
.erow1{{height:40px;display:flex;align-items:center;padding:0 14px;gap:8px}}.ettl{{font-weight:600;font-size:13px}}.esub{{color:#9a9a9e;font-size:11.5px;margin-left:6px}}.emid{{flex:1}}
.epill{{height:28px;border:1px solid rgba(255,255,255,.14);border-radius:8px;background:rgba(255,255,255,.07);color:#f0f0f2;font:inherit;font-size:12px;padding:0 10px;display:flex;align-items:center;gap:5px}}.ek2{{font-size:10.5px;color:#c9c9cc;margin-left:4px;font-family:'Segoe UI'}}
.eprimary{{height:28px;border:0;border-radius:8px;background:linear-gradient(#3b8bff,#1a5fd0);color:#fff;font:inherit;font-size:12.5px;font-weight:600;padding:0 12px;display:flex;align-items:center;gap:6px;box-shadow:0 1px 2px rgba(0,0,0,.4)}}.ek3{{background:rgba(255,255,255,.22);border-radius:6px;padding:0 5px;font-size:11px;margin-left:2px}}
.erow2{{height:46px;display:flex;align-items:center;padding:0 14px 6px;gap:10px}}.eseg{{display:flex;gap:1px;background:rgba(0,0,0,.35);border-radius:9px;padding:2px}}.eseg.small .et{{width:36px}}
.et{{position:relative;width:44px;height:34px;border:0;border-radius:7px;background:transparent;color:#f0f0f2;display:flex;align-items:center;justify-content:center}}.et>svg{{margin:0 8px 6px 0}}.et.on{{background:rgba(255,255,255,.14);box-shadow:0 1px 2px rgba(0,0,0,.4)}}.et.dis{{opacity:.35}}.ek{{position:absolute;right:4px;bottom:1px;font-size:10.5px;color:#c9c9cc;font-family:'Segoe UI'}}
.estyle{{display:flex;align-items:center;gap:6px;background:rgba(0,0,0,.35);border-radius:9px;padding:5px 10px}}.ecur{{width:22px;height:22px;border-radius:7px;display:inline-block;margin-right:4px;box-shadow:0 0 0 1px rgba(255,255,255,.3)}}.esw{{width:16px;height:16px;border-radius:5px;display:inline-block}}.esw.cur{{box-shadow:0 0 0 2px #2a2b2f,0 0 0 3px #fff}}.esep{{width:1px;height:18px;background:rgba(255,255,255,.15);margin:0 4px}}.etk{{width:26px;height:20px;border-radius:5px;display:flex;align-items:center;justify-content:center}}.etk i{{display:block;width:14px;background:#eee;border-radius:2px}}.etk.cur{{background:rgba(255,255,255,.18)}}
.ecanvas{{height:456px;background:{CANVAS};display:flex;align-items:center;justify-content:center;overflow:hidden}}
.equick{{height:70px;background:#26272b;border-top:1px solid #121214;display:flex;align-items:center;gap:8px;padding:0 14px}}.earr{{color:#9a9a9e;display:flex}}.eth{{width:76px;height:48px;border-radius:7px}}.eth.cur{{box-shadow:0 0 0 2px #26272b,0 0 0 4px #2D7DFF}}.ehint{{font-size:11.5px;color:#9a9a9e}}
.cmp td:first-child{{white-space:nowrap;font-weight:600}}.good{{color:#15803d;font-weight:600}}.bad{{color:#b91c1c;font-weight:600}}.mid{{color:#92400e;font-weight:600}}
"""
js = "function show(i){document.querySelectorAll('nav button').forEach((b,j)=>b.classList.toggle('on',i===j));document.querySelectorAll('.tab').forEach((t,j)=>t.classList.toggle('on',i===j));window.scrollTo(0,0)}"

intro = f"""<p class='lead'><b>2026-11-08 사용자 결정 반영판.</b> 되돌리기·다시 버튼 없음(Ctrl+Z/Y만), 배율 선택 UI 없음(Ctrl+휠·Ctrl+/−·Ctrl+0, 해상도·배율은 상태줄에 참고 표시), 상단 동작은 복사·저장·설정 세 개의 보통 버튼(강조색 "복사 후 닫기" 없음, Enter는 그대로), 최근 캡처는 항상 보이고 좌우 스크롤. 모자이크 아이콘은 픽셀 격자로 바꾸고 단축키 글자와 겹치지 않게 아이콘을 밀었다.</p><p class='lead'>요청: 안 다섯 개, 맥 제품을 연상시킬 정도의 세련됨. 다섯 안 모두 공통 언어를 쓴다. 중간 회색 캔버스(#58595C, 네이버 캡처에서 가져옴, 현재 빌드에 이미 적용), 이미지는 모서리 둥근 카드 + 그림자, 아이콘은 1.5px 선 한 가지 규격, 버튼 모서리 8~10px, 상태는 배경 투명도로만, 단축키는 모든 버튼에 작게 상시. 다른 것은 "구조"다. 안 A·B·C·D·E 순서로 보고 마지막 탭에서 비교한다. Codex가 낸 안은 참고로 별도 탭에 둔다.</p>
<h3>기준이 된 네이버 캡처 화면</h3><img class='shot' src='{naver_img}' alt=''><p class='cap'>사용자 제공. 중간 회색 캔버스 #58595C, 밝은 툴바 #E7E7E7, 하단 필름 스트립 #454954.</p>"""

def plan_tab(title, lead, mock, points):
    return f"<p class='lead'><b>{title}.</b> {lead}</p>{mock}<h4>이 안의 생각</h4><ul>{''.join(f'<li>{p}</li>' for p in points)}</ul>"

tabA = plan_tab("안 A — Fluent 미니멀 (사용자 선호 1)", "한 줄 아이콘 툴바(도구 7 · 색·굵기 · 오른쪽 복사·저장·설정), 아래 최근 캡처 상시 스트립, 선택 시 요소 위 띠. Windows 11 Fluent 다크를 중간 회색 캔버스 위에. 되돌리기·배율 선택 UI는 없고 상태줄에 해상도·배율을 참고로 보인다.", plan_a(), [
    "요소가 가장 적다. 처음 보는 화면에 '뭐가 많다'는 느낌이 없다.",
    "색·굵기는 미리보기 버튼 + 팝오버(또는 상시 한 줄). 선택 중엔 요소 위 띠. 색 견본은 라운드 사각형.",
    "약점: 필요할 때 나타나는 것(팝오버·띠)이 있어 처음엔 찾게 된다. 맥 느낌보다는 Windows 11 느낌. 시스템 제목줄이라 구현 위험은 가장 낮다."])
tabB = plan_tab("안 B — 라이트 글래스", "네이버 캡처의 구조(밝은 툴바에 큰 아이콘+라벨, 아래 필름 스트립)를 macOS Sonoma의 반투명 밝은 툴바·세그먼트 컨트롤·알약 버튼으로 다시 그렸다. 도구 7개는 하나의 세그먼트 안에 들어 있고 선택된 것만 흰 카드로 떠오른다.", plan_b(), [
    "익숙함이 가장 높다. 네이버 캡처를 쓰던 눈에 위치가 같고, 아이콘 아래 라벨이 있어 처음 찾기 쉽다.",
    "밝은 툴바(검정 글자 대비 약 14:1) + 회색 캔버스 + 밝은 스트립. 네이버의 3톤 혼합을 밝은 2톤으로 정리해 맥 '라이트 모드'처럼 보이게 했다.",
    "필름 스트립은 상시(76px). P11 전환 보호는 스트립 위 확인 띠.",
    "약점: 세로 공간을 가장 많이 쓴다(툴바 70 + 스트립 76). 라이트 리소스 한 벌이 더 든다. 공수 약 14h."])
tabC = plan_tab("안 C — 작업대형(인스펙터)", "도구는 왼쪽 세로 레일, 속성은 오른쪽 인스펙터 패널. Pixelmator·Keynote의 인스펙터 문법. 요소를 선택하면 패널 맨 위가 '선택: 둥근사각형 · 위치 · 크기 · 삭제'로 바뀌고 색·굵기·글자 크기는 항상 같은 자리에 있다. 최근 캡처는 패널 아래 세로 목록.", plan_c(), [
    "P4(색·굵기가 멀다)와 P10(선택 상태가 안 보인다)을 구조로 푼다. 팝오버·띠가 없다.",
    "세로 공간이 가장 넓다(위 40 + 아래 24). 가로가 넓은 4K·RDP 화면에 맞다.",
    "패널은 F4로 접히고, 작은 캡처를 열면 자동으로 접히는 규칙이 필요하다.",
    "약점: 레일에 라벨이 없어 처음엔 툴팁 의존(단축키 글자는 있음). 공수 약 16h."])
tabD = plan_tab("안 D — 플로팅 팔레트", "창 전체가 캔버스다. 도구는 왼쪽에 떠 있는 반투명 세로 캡슐, 색·굵기는 위 가운데 알약, 저장·복사 후 닫기는 오른쪽 위 알약, 최근 캡처는 아래 가운데 떠 있는 트레이. macOS 미리보기(Preview)의 마크업 툴바와 Shottr의 오버레이 문법. 이미지가 화면의 주인공이고 UI는 그 위에 얹힌 유리판이다.", plan_d(), [
    "가장 '맥답다'. 반투명 캡슐, 완전한 알약 버튼, 강조색 그림자. 고정 바가 없어 창이 작아도 캔버스가 줄지 않는다.",
    "복사 후 닫기가 오른쪽 위에 떠 있어 시선 동선이 짧다. 트레이는 캔버스 아래 끝에 있어 작업을 가리지 않고, Ctrl+H로 숨긴다.",
    "WPF 구현: 캔버스 위 Grid에 반투명 Border들을 겹치면 된다. 블러(backdrop)는 WPF에 없어 반투명 단색(알파 82%)으로 대신한다. 캡슐이 이미지 위를 가릴 때 자동으로 밀어 주는 규칙 하나가 필요.",
    "약점: 큰 이미지에서 캡슐이 그림 위에 겹친다(반투명이라 보이긴 함). 처음엔 '툴바가 어디 있지' 할 수 있어 첫 실행 힌트 한 번. 공수 약 15h."])
tabE = plan_tab("안 E — 통합 툴바 (사용자 선호 2)", "제목줄과 툴바를 하나의 높은 바로 합친 macOS '통합 툴바'. 첫 줄은 앱 이름과 해상도·배율(참고 표시), 오른쪽 복사·저장·설정, 둘째 줄은 도구 세그먼트와 색·굵기 세그먼트. 아래는 CleanShot X의 'Quick Access' 느낌으로 최근 캡처 줄이 항상 보이고 좌우 스크롤. 캔버스는 큰 둥근 카드 하나.", plan_e(), [
    "위쪽에 모든 조작이 모여 있어 아래는 작업만 한다. 세그먼트 컨트롤 두 개(도구 / 스타일)라 '어디가 무엇'이 한눈에 갈린다.",
    "제목줄을 통합하려면 WPF에서 WindowChrome으로 커스텀 제목줄을 써야 한다. v2에서 '시스템 제목줄 유지'를 원칙으로 삼았던 것과 충돌하므로, 이 안을 고르면 그 원칙을 뒤집는다(RDP·접근성 검증 필요).",
    "Quick Access 줄은 70px 상시. 전환 보호는 줄 위 확인 띠.",
    "약점: 커스텀 제목줄의 함정(스냅·최대화·DPI 전환). 공수 약 17h."])

if has_codex:
    tabX = f"<p class='lead'>Codex(OpenAI)가 네이버 캡처 화면·안 A 목업·현재 툴바 사진을 보고 낸 독자 안이다. 글은 Codex 원문, 그림은 Codex가 이미지 생성 도구로 그린 목업이다(세부 글자는 정확하지 않을 수 있어 구조 참고용).</p>"
    if codex_img: tabX += f"<img class='shot' src='{codex_img}' alt=''>"
    tabX += """<h4>Codex 안을 보고 (취합자 메모)</h4><ul>
<li>구조는 안 C(작업대형)의 라이트 버전이다. 왼쪽 패널에 <b>도구 이름 + 키캡</b>을 같은 열로 정렬한 것이 가장 좋은 아이디어이고, 안 C의 세로 레일(아이콘만)보다 처음 찾기 쉽다. 안 C에 이 방식을 가져오면 "익숙함" 약점이 사라진다.</li>
<li>상태줄의 <b>"편집됨 · 클립보드에는 원본"</b> 표시는 우리 안 다섯 개에 없던 것이다. 자동 복사 뒤 편집하면 클립보드와 화면이 달라지는데, 그 상태를 글자로 알려 준다. 어느 안을 고르든 가져올 만하다.</li>
<li>맥 같은 세련됨 기준으로는 다섯 안보다 평평하고 Windows 기본 느낌이 강하다. 최근 캡처 띠가 166 DIP로 가장 두꺼워 세로 공간을 많이 쓴다.</li>
<li>"캡처별 편집 상태 보존"을 가장 큰 추가 공수로 짚은 것은 정확하다. 우리는 P11을 확인 띠로 막는 쪽을 택했다.</li></ul>"""
    tabX += md_blocks(codex_text)
else:
    tabX = "<p class='lead'>Codex 안이 아직 도착하지 않았다. 도착하면 이 탭에 넣는다.</p>"

tabCmp = f"""<p class='lead'>같은 기준으로 다섯 안을 본다. 기준은 사용자가 말한 것(구리지 않을 것, 맥 같은 세련됨, 단축키 보일 것, 익숙할 것)과 검수에서 확정된 것(가장 짧은 흐름, P11 보호, 대비, WPF 구현 가능성)이다.</p>
<table class='cmp'><thead><tr><th>기준</th><th>A Fluent 미니멀</th><th>B 라이트 글래스</th><th>C 작업대형</th><th>D 플로팅 팔레트</th><th>E 통합 툴바</th><th>Codex 고정 작업대</th></tr></thead><tbody>
<tr><td>맥 같은 세련됨</td><td><span class='mid'>보통</span> Win11 느낌</td><td><span class='good'>높음</span> 라이트 모드</td><td><span class='good'>높음</span> 인스펙터</td><td><span class='good'>가장 높음</span> Preview·Shottr</td><td><span class='good'>높음</span> CleanShot</td><td><span class='mid'>보통</span> 평평한 Windows 라이트</td></tr>
<tr><td>익숙함(네이버 경험)</td><td>보통</td><td><span class='good'>가장 높음</span></td><td>보통</td><td>낮음(첫 실행 힌트)</td><td>보통</td><td><span class='good'>높음</span> 도구명+키캡</td></tr>
<tr><td>복사 흐름</td><td>Enter / 복사 버튼</td><td>Enter / 복사 버튼</td><td>Enter / 복사 버튼</td><td>Enter / 복사 버튼(오른쪽 위 알약)</td><td>Enter / 복사 버튼</td><td>Enter / 복사 버튼</td></tr>
<tr><td>단축키 가시성</td><td>모든 버튼</td><td>모든 버튼, 밝은 배경 유리</td><td>레일·패널·명령줄</td><td>캡슐 안, 반투명 배경이라 대비 확인 필요</td><td>세그먼트 안</td><td><span class='good'>가장 명확</span> 키캡 열 정렬</td></tr>
<tr><td>색·굵기·선택 상태(P4·P10)</td><td>팝오버/띠</td><td>상시 + 띠</td><td><span class='good'>패널 고정</span></td><td>위 알약 상시 + 띠</td><td>세그먼트 상시 + 띠</td><td><span class='good'>패널 고정</span>(C와 같음)</td></tr>
<tr><td>캔버스 공간(섬네일 상시 포함)</td><td>세로 −44−74−24</td><td><span class='bad'>세로 −70−76−26</span></td><td>세로 −40−74−24, 가로 −284</td><td><span class='good'>전면</span>(캡슐·트레이가 겹침)</td><td>세로 −86−70</td><td><span class='bad'>세로 −60−166</span>, 가로 −260</td></tr>
<tr><td>WPF 구현 위험</td><td>낮음</td><td>낮음(라이트 리소스)</td><td>낮음(패널 접힘 규칙)</td><td>중간(겹침 회피 규칙, 블러 없음)</td><td><span class='bad'>높음</span>(커스텀 제목줄)</td><td>낮음</td></tr>
<tr><td>공수</td><td>15h</td><td>14h</td><td>16h</td><td>15h</td><td>17h</td><td>5~7.5인일(Codex 자체 추정)</td></tr>
</tbody></table>
<h3>사용자 선택과 다음 단계</h3>
<p><b>사용자 선택(2026-11-08 18시): 안 A와 안 E.</b> 두 안을 기준으로 상세 명세를 다시 쓴다. 두 안의 차이는 사실상 하나다. 제목줄을 시스템에 맡기느냐(A), 툴바와 합치느냐(E). 나머지(도구 7, 색·굵기, 복사·저장·설정 세 버튼, 상시 스트립, 상태줄 해상도·배율, Ctrl+휠 배율)는 같은 규칙으로 맞출 수 있다. 그래서 권하는 진행은 <b>A의 구조로 먼저 구현하고, E의 통합 제목줄은 WindowChrome 검증(RDP·스냅·DPI 전환)을 따로 한 뒤 옵션으로 얹는 것</b>이다. 그러면 E의 위험이 A의 완성을 막지 않는다.</p>
<h3>원래 추천(참고)</h3>
<p>"맥 같은 세련됨"을 최우선으로 두면 <b>안 D(플로팅 팔레트)</b>가 1순위였다. 캔버스가 전면이고 UI가 반투명 캡슐로 떠 있어 다섯 중 가장 제품 같아 보이고, 섬네일 트레이가 항상 떠 있어도 캔버스를 줄이지 않는다. 위험은 둘뿐이다. 캡슐이 큰 이미지 위를 가릴 때 밀어 주는 규칙과, WPF에 블러가 없어 반투명 단색으로 대신한다는 점. 둘 다 구현 메모 수준이다.</p>
<p>세련됨과 익숙함을 함께 보면 <b>안 B(라이트 글래스)</b>가 2순위다. 네이버 캡처를 쓰던 눈에 위치가 같고 밝은 톤이 대비에 유리하다. 세로 공간을 많이 쓰는 것만 감수하면 된다. 가로 4K에서 속성 패널을 즐겨 쓰신다면 <b>안 C</b>가 작업 효율로는 최고다. 안 E는 가장 CleanShot 같지만 커스텀 제목줄이라 RDP 환경에서 위험을 안고 간다. 안 A는 안전한 기본값이다.</p>
<p>절충도 가능하다. 안 D의 캔버스 전면 + 플로팅 팔레트에 안 C의 접이식 인스펙터(F4)를 더하면, 평소엔 D처럼 깨끗하고 속성을 많이 만질 때만 C처럼 쓴다. 고르시면 그 안으로 상세 명세(안 A v2 수준)를 쓰고 구현에 들어간다.</p>"""

tabs = [("기준", intro), ("안 A", tabA), ("안 B", tabB), ("안 C", tabC), ("안 D", tabD), ("안 E", tabE), ("Codex 참고안", tabX), ("비교·추천", tabCmp)]
page = f"""<!DOCTYPE html><html lang="ko"><head><meta charset="utf-8"><title>shotbox 편집창 UX 개선안 5안 비교</title><style>{css}</style></head><body>
<header><h1>shotbox 편집창 UX 개선안 — 5안 비교 (A·B·C·D·E) + Codex 참고안</h1><p>2026-11-08 · 공통: 중간 회색 캔버스 #58595C, 둥근 카드 이미지, 1.5px 아이콘, 모든 버튼에 단축키 · 안 A 상세: 2026-11-08_편집창-UX-개선안-목업.html</p></header>
<nav>{"".join(f'<button class="{"on" if i==0 else ""}" onclick="show({i})">{t}</button>' for i,(t,_) in enumerate(tabs))}</nav>
<main>{"".join(f'<div class="tab{" on" if i==0 else ""}">{b}</div>' for i,(_,b) in enumerate(tabs))}</main><script>{js}</script></body></html>"""
open(OUT, "w", encoding="utf-8").write(page)
print(OUT, round(os.path.getsize(OUT)/1024), "KB", "codex:", has_codex, bool(codex_img))
