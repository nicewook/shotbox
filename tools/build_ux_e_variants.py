# -*- coding: utf-8 -*-
"""안 E(통합 툴바) 배치 변형 3종. 창 조절 버튼은 오른쪽(Windows 정석), 복사·저장·설정은 색·굵기(속성) 옆."""
import base64, io, os
from PIL import Image

SRC = os.path.expanduser(r"~\scratchpad\shotbox-test")
OUT = r"D:\dev\shotbox\docs\2026-11-08_편집창-UX-안E-배치변형-3종.html"
CANVAS = "#58595C"

def uri_png(path):
    with open(path, "rb") as f: return "data:image/png;base64," + base64.b64encode(f.read()).decode()

ICONS = {
    "rect": '<rect x="3" y="5" width="14" height="10" rx="2.5"/>', "line": '<path d="M4 16 L16 4"/>', "arrow": '<path d="M4 16 L15 5 M9 5 h6 v6"/>',
    "text": '<path d="M5 5 h10 M10 5 v10 M8 15 h4"/>',
    "mosaic": '<rect x="2.5" y="2.5" width="15" height="15" rx="1.5"/><path d="M2.5 7.5h15M2.5 12.5h15M7.5 2.5v15M12.5 2.5v15" stroke-width="1"/><path d="M2.5 2.5h5v5h-5zM12.5 2.5h5v5h-5zM7.5 7.5h5v5h-5zM2.5 12.5h5v5h-5zM12.5 12.5h5v5h-5z" fill="currentColor" stroke="none" opacity=".55"/>',
    "number": '<circle cx="10" cy="10" r="7"/><path d="M8.5 8 L10.5 6.5 V13.5"/>', "crop": '<path d="M6 2v12h12 M2 6h12v12"/>',
    "save": '<path d="M4 3h9l3 3v11H4z M7 3v5h6V3 M7 16v-5h6v5"/>', "copy": '<rect x="7" y="7" width="10" height="10" rx="1.5"/><path d="M3 13V4a1 1 0 0 1 1-1h9"/>',
    "gear": '<circle cx="10" cy="10" r="2.5"/><path d="M10 2.5v2.2M10 15.3v2.2M2.5 10h2.2M15.3 10h2.2M4.7 4.7l1.6 1.6M13.7 13.7l1.6 1.6M4.7 15.3l1.6-1.6M13.7 6.3l1.6-1.6"/>',
    "left": '<path d="M12 5 l-5 5 5 5"/>', "right": '<path d="M8 5 l5 5-5 5"/>', "help": '<circle cx="10" cy="10" r="7.5"/><path d="M8 8a2 2 0 1 1 3 1.7c-.8.5-1 1-1 1.8 M10 14.5v.1"/>',
}
def ico(n, s=20, sw=1.5): return f'<svg width="{s}" height="{s}" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="{sw}" stroke-linecap="round" stroke-linejoin="round">{ICONS[n]}</svg>'
TOOLS = [("rect", "둥근사각형", "R"), ("line", "선", "L"), ("arrow", "화살표", "A"), ("text", "텍스트", "T"), ("mosaic", "모자이크", "M"), ("number", "번호", "N"), ("crop", "크롭", "C")]
PAL = ["#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#AF52DE", "#FFFFFF", "#111111"]
mock_img = uri_png(os.path.join(SRC, "mock-capture.png"))
ANNO = '''<svg class="anno" viewBox="0 0 1000 600"><rect x="248" y="96" width="470" height="236" rx="6" fill="none" stroke="#FF3B30" stroke-width="4"/><path d="M560 420 L820 330" stroke="#FF3B30" stroke-width="4" stroke-linecap="round"/><path d="M820 330 l-26 2 l10 -22 z" fill="#FF3B30"/><circle cx="300" cy="420" r="16" fill="#FF3B30" stroke="#fff" stroke-width="2"/><text x="300" y="427" text-anchor="middle" font-size="18" font-weight="700" fill="#fff" font-family="Segoe UI">1</text></svg>'''

def tools_seg(): return '<div class="eseg">' + "".join(f'<button class="et{" on" if i==0 else ""}" title="{l} ({k})">{ico(ic,19)}<span class="ek">{k}</span></button>' for i,(ic,l,k) in enumerate(TOOLS)) + '</div>'
def style_seg(): return '<div class="estyle"><span class="ecur" style="background:#FF3B30"></span>' + "".join(f'<span class="esw{" cur" if c=="#FF3B30" else ""}" style="background:{c}"></span>' for c in PAL) + '<span class="esep"></span>' + "".join(f'<span class="etk{" cur" if v==4 else ""}"><i style="height:{v}px"></i></span>' for v in (2,4,6)) + '</div>'
def actions(compact=False):
    if compact:
        return '<div class="eacts">' + "".join(f'<button class="eic" title="{l}">{ico(i,17)}<span class="ek">{k}</span></button>' for i,l,k in (("copy","복사","⌃C"),("save","저장","⌃S"),("gear","설정",""))) + '</div>'
    return '<div class="eacts">' + "".join(f'<button class="epill">{ico(i,15)} {l}{f"<span class=ek2>{k}</span>" if k else ""}</button>' for i,l,k in (("copy","복사","⌃C"),("save","저장","⌃S"),("gear","설정",""))) + '</div>'
WINBTNS = '<span class="wbtns"><span>—</span><span>▢</span><span class="x">✕</span></span>'
def strip(sub=False): return '<div class="equick"><span class="earr">' + ico("left",14) + '</span>' + "".join(f'<div class="eth{" cur" if i==0 else ""}" style="background:linear-gradient({30*i}deg,#3b4252,#1f232b)"></div>' for i in range(7)) + '<span class="earr">' + ico("right",14) + '</span><span class="emid"></span>' + ('<span class="esub">1000×600 · 100%</span><span class="esep"></span>' if sub else '') + '<span class="ehint">둥근사각형 · 클릭=선택 · Ctrl+드래그=새로 · 휠 굵기 · Ctrl+휠 배율</span>' + ico("help",14) + '</div>'
def canvas(): return f'<div class="ecanvas"><div class="imgbox"><img src="{mock_img}" alt="">{ANNO}</div></div>'

def variant1():
    # 1줄: 제목·해상도 ─ 창 조절(오른쪽). 2줄: 도구 ─ (여백) ─ 색·굵기 + 복사·저장·설정
    return f'''<div class="win"><div class="eunified">
  <div class="erow1"><span class="appico"></span><span class="ettl">shotbox</span><span class="esub">1000×600 · 100%</span><span class="emid"></span>{WINBTNS}</div>
  <div class="erow2">{tools_seg()}<span class="emid"></span>{style_seg()}{actions()}</div>
</div>{canvas()}{strip()}</div>'''

def variant2():
    # 1줄: 제목·해상도 ─ 복사·저장·설정 ─ 창 조절. 2줄: 도구 ─ 색·굵기(오른쪽)
    return f'''<div class="win"><div class="eunified">
  <div class="erow1"><span class="appico"></span><span class="ettl">shotbox</span><span class="esub">1000×600 · 100%</span><span class="emid"></span>{actions()}<span class="wsep"></span>{WINBTNS}</div>
  <div class="erow2">{tools_seg()}<span class="emid"></span>{style_seg()}</div>
</div>{canvas()}{strip()}</div>'''

def variant3():
    # 한 줄 통합: 제목 ─ 도구 ─ 색·굵기 ─ 복사·저장·설정(아이콘) ─ 창 조절
    return f'''<div class="win"><div class="eunified one">
  <div class="erow1 tall"><span class="appico"></span><span class="ettl">shotbox</span>{tools_seg()}{style_seg()}{actions(compact=True)}<span class="emid"></span>{WINBTNS}</div>
</div>{canvas()}{strip(sub=True)}</div>'''

css = f"""
*{{box-sizing:border-box}}body{{margin:0;font-family:'Malgun Gothic','Segoe UI',sans-serif;color:#222;background:#fafafa;line-height:1.55}}
header{{background:#1f2937;color:#fff;padding:22px 32px}}header h1{{margin:0 0 6px;font-size:22px}}header p{{margin:0;color:#cbd5e1;font-size:13px}}
main{{max-width:1240px;margin:0 auto;padding:24px 32px 80px}}h3{{margin:34px 0 10px;font-size:17px;border-left:4px solid #ef4444;padding-left:10px}}
p.lead{{font-size:15px;background:#fff;border:1px solid #e5e7eb;padding:14px 16px;border-radius:6px}}p.cap{{font-size:13px;color:#555;margin:8px 0 0}}ul{{font-size:14px}}
.win{{width:1100px;border-radius:10px;overflow:hidden;font-family:'Segoe UI Variable','Segoe UI','Malgun Gothic',sans-serif;font-size:12px;position:relative;box-shadow:0 24px 60px rgba(0,0,0,.35);margin:10px 0;border:1px solid rgba(0,0,0,.25);background:#1f2023;color:#f0f0f2}}
.imgbox{{position:relative;width:760px;border-radius:12px;overflow:hidden;box-shadow:0 18px 40px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.08)}}.imgbox img{{display:block;width:100%}}.anno{{position:absolute;inset:0;width:100%;height:100%}}
.appico{{width:16px;height:16px;border-radius:4px;background:linear-gradient(135deg,#1e5bd8,#0f2f73);display:inline-block;margin-right:8px}}
.eunified{{background:linear-gradient(#34353a,#2a2b2f);border-bottom:1px solid #121214;box-shadow:0 1px 0 rgba(255,255,255,.06) inset}}
.erow1{{height:40px;display:flex;align-items:center;padding:0 0 0 14px;gap:8px}}.erow1.tall{{height:52px;gap:10px}}.ettl{{font-weight:600;font-size:13px}}.esub{{color:#9a9a9e;font-size:11.5px;margin-left:4px}}.emid{{flex:1}}
.wbtns{{display:flex;align-self:stretch;margin-left:4px}}.wbtns span{{width:46px;display:flex;align-items:center;justify-content:center;color:#cfcfd2;font-size:12px}}.wbtns span:hover{{background:rgba(255,255,255,.08)}}.wbtns .x:hover{{background:#c42b1c;color:#fff}}.wsep{{width:1px;height:20px;background:rgba(255,255,255,.12);margin:0 6px}}
.erow2{{height:46px;display:flex;align-items:center;padding:0 14px 6px;gap:10px}}
.eseg{{display:flex;gap:1px;background:rgba(0,0,0,.35);border-radius:9px;padding:2px}}
.et{{position:relative;width:44px;height:34px;border:0;border-radius:7px;background:transparent;color:#f0f0f2;display:flex;align-items:center;justify-content:center}}.et>svg{{margin:0 8px 6px 0}}.et.on{{background:rgba(255,255,255,.14);box-shadow:0 1px 2px rgba(0,0,0,.4)}}.ek{{position:absolute;right:4px;bottom:1px;font-size:10.5px;color:#c9c9cc;font-family:'Segoe UI'}}
.estyle{{display:flex;align-items:center;gap:6px;background:rgba(0,0,0,.35);border-radius:9px;padding:5px 10px}}.ecur{{width:22px;height:22px;border-radius:6px;display:inline-block;margin-right:4px;box-shadow:0 0 0 1px rgba(255,255,255,.3)}}.esw{{width:16px;height:16px;border-radius:4px;display:inline-block}}.esw.cur{{box-shadow:0 0 0 2px #2a2b2f,0 0 0 3px #fff}}.esep{{width:1px;height:18px;background:rgba(255,255,255,.15);margin:0 4px}}.etk{{width:26px;height:20px;border-radius:5px;display:flex;align-items:center;justify-content:center}}.etk i{{display:block;width:14px;background:#eee;border-radius:2px}}.etk.cur{{background:rgba(255,255,255,.18)}}
.eacts{{display:flex;gap:4px;align-items:center}}.epill{{height:30px;border:1px solid rgba(255,255,255,.14);border-radius:8px;background:rgba(255,255,255,.07);color:#f0f0f2;font:inherit;font-size:12px;padding:0 10px;display:flex;align-items:center;gap:5px}}.ek2{{font-size:10.5px;color:#c9c9cc;margin-left:4px;font-family:'Segoe UI'}}
.eic{{position:relative;width:40px;height:34px;border:1px solid rgba(255,255,255,.14);border-radius:8px;background:rgba(255,255,255,.07);color:#f0f0f2;display:flex;align-items:center;justify-content:center}}.eic>svg{{margin:0 6px 6px 0}}
.ecanvas{{height:456px;background:{CANVAS};display:flex;align-items:center;justify-content:center;overflow:hidden}}
.equick{{height:70px;background:#26272b;border-top:1px solid #121214;display:flex;align-items:center;gap:8px;padding:0 14px;color:#9a9a9e}}.earr{{display:flex}}.eth{{width:76px;height:48px;border-radius:7px;flex:none}}.eth.cur{{box-shadow:0 0 0 2px #26272b,0 0 0 4px #2D7DFF}}.ehint{{font-size:11.5px;white-space:nowrap}}.esub{{white-space:nowrap}}.one .et{{width:40px}}.one .esw{{width:14px;height:14px}}.one .estyle{{padding:5px 8px;gap:5px}}
table{{border-collapse:collapse;width:100%;background:#fff;font-size:13.5px;margin:8px 0}}th,td{{border:1px solid #e5e7eb;padding:7px 9px;vertical-align:top;text-align:left}}th{{background:#f3f4f6}}
"""
page = f"""<!DOCTYPE html><html lang="ko"><head><meta charset="utf-8"><title>안 E 배치 변형 3종</title><style>{css}</style></head><body>
<header><h1>안 E(통합 툴바) 배치 변형 3종</h1><p>2026-11-08 · 공통: 창 조절 버튼은 오른쪽(Windows 정석), 복사·저장·설정은 색·굵기(속성) 옆, 되돌리기·배율 선택 없음, 최근 캡처 상시, 라운드 사각형 색 견본, 캔버스 #58595C</p></header><main>
<p class='lead'>"창 조절은 오른쪽, 복사·저장·설정은 속성 옆 오른쪽"을 세 가지로 읽었다. 1안은 둘째 줄 오른쪽에 색·굵기 뒤로 세 버튼을 붙인 것(가장 글자 그대로), 2안은 세 버튼을 첫째 줄 창 조절 왼쪽으로 올린 것(둘째 줄은 도구와 속성만), 3안은 제목줄 하나에 전부 넣은 한 줄 통합이다.</p>

<h3>E-1 · 둘째 줄 오른쪽에 속성 + 복사·저장·설정</h3>{variant1()}
<p class='cap'>첫째 줄: 앱 이름·해상도·배율(참고) ─ 창 조절. 둘째 줄: 도구 세그먼트 ─ (여백) ─ 색·굵기 ─ 복사·저장·설정. 속성과 동작이 한 줄에 나란히 있어 "그리고 → 색 고르고 → 복사"가 오른쪽 한 구역에서 끝난다. 첫째 줄이 비어 보이는 것이 단점.</p>

<h3>E-2 · 복사·저장·설정을 첫째 줄 창 조절 옆으로</h3>{variant2()}
<p class='cap'>첫째 줄: 앱 이름·해상도 ─ 복사·저장·설정 ─ 창 조절. 둘째 줄: 도구 ─ 색·굵기. 위 줄은 "파일 동작", 아래 줄은 "그리기"로 역할이 갈린다. 첫째 줄의 빈 공간을 쓰고 둘째 줄이 가벼워진다. 닫기(✕) 바로 옆에 설정이 있어 오클릭을 피하려면 구분선 하나를 둔다(그려 둠).</p>

<h3>E-3 · 한 줄 통합(제목·도구·속성·동작·창 조절)</h3>{variant3()}
<p class='cap'>제목줄 하나(52px)에 전부. 복사·저장·설정은 아이콘 + 단축키 글자만. 해상도·배율은 자리가 없어 아래 최근 캡처 줄 오른쪽으로 옮겼다. 가장 맥 통합 툴바답고 세로를 가장 아낀다(위 52 + 아래 70). 대신 폭 1100px에서 이미 빡빡해 작은 창(≤ 980px)에서는 색 견본을 접어야 한다.</p>

<h3>비교</h3>
<table><thead><tr><th></th><th>E-1</th><th>E-2</th><th>E-3</th></tr></thead><tbody>
<tr><td>상단 높이</td><td>86px</td><td>86px</td><td><b>52px</b></td></tr>
<tr><td>역할 구분</td><td>1줄 창 / 2줄 그리기+동작</td><td><b>1줄 파일 동작 / 2줄 그리기</b></td><td>한 줄에 혼재</td></tr>
<tr><td>복사까지 시선</td><td>둘째 줄 오른쪽 끝</td><td>첫째 줄 오른쪽(닫기 옆)</td><td>가운데 오른쪽</td></tr>
<tr><td>작은 창 대응</td><td>여유 있음</td><td>여유 있음</td><td>980px 아래에서 접기 필요</td></tr>
<tr><td>WindowChrome 위험</td><td colspan="3">셋 다 같음(커스텀 제목줄). 창 조절 버튼을 직접 그리므로 스냅 레이아웃(Win11 ▢ 호버 메뉴)은 별도 구현</td></tr>
</tbody></table>
<p class='cap'>제 추천은 <b>E-2</b>다. "속성 옆 오른쪽"이라는 말에는 E-1이 더 가깝지만, E-2가 위아래 역할이 또렷하고 첫째 줄의 빈 공간을 써서 균형이 좋다. 어느 쪽이든 상세 명세는 같은 규칙으로 쓸 수 있으니 번호만 알려 주시면 된다.</p>
</main></body></html>"""
open(OUT, "w", encoding="utf-8").write(page)
print(OUT, round(os.path.getsize(OUT)/1024), "KB")
