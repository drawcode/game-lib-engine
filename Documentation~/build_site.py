#!/usr/bin/env python3
"""Build static HTML documentation for GitHub Pages from README.md and Documentation~/.

Usage:
  python3 Documentation~/build_site.py [--out dist] [--check]
"""
import argparse
import html
import os
import posixpath
import re
import shutil
import sys
from pathlib import Path

DOCS_DIR = Path(__file__).resolve().parent
ROOT = DOCS_DIR.parent
REPO_NAME = "game-lib-engine"
REPO_URL = f"https://github.com/drawcode/{REPO_NAME}"
SITE_URL = f"https://drawcode.github.io/{REPO_NAME}/"
SITE_TITLE = f"{REPO_NAME} - Unity C# Base Library"
SITE_DESC = "Core Unity C# plumbing: events, data and profiles, UI backends, tweens, haptics, pooling, cameras, and build tools."
GTM_ID = "GTM-N8QVPMZS"
ACCENT = "#43e5fb"

HTML_TAGS = ("details", "summary", "p", "a", "img", "sub", "b", "br", "div", "strong", "em", "code", "kbd")
TAG_RE = re.compile(r"</?(%s)(\s[^<>]*)?/?>" % "|".join(HTML_TAGS), re.I)
BLOCK_HTML_RE = re.compile(r"^\s*</?(details|summary|p|div|img|a)\b", re.I)
LIST_RE = re.compile(r"^( {0,3})([-*+]|\d+[.)])( +|$)")
FENCE_RE = re.compile(r"^(\s*)(```+|~~~+)\s*([\w+-]*)\s*$")


class Linker:
    def __init__(self, src_repo_path, pages, assets):
        self.src_dir = posixpath.dirname(src_repo_path)
        self.pages = pages
        self.assets = assets

    def __call__(self, href):
        if not href or re.match(r"^[a-z][a-z0-9+.-]*:|^//|^#", href, re.I):
            return href
        path, _, frag = href.partition("#")
        is_dir = path.endswith("/") or path in ("", ".", "..")
        repo = posixpath.normpath(posixpath.join(self.src_dir, path)) if path else posixpath.normpath(self.src_dir or ".")
        repo = "" if repo == "." else repo
        target = None
        if repo in self.pages:
            target = self.pages[repo]
        elif posixpath.join(repo, "README.md").lstrip("/") in self.pages:
            target = self.pages[posixpath.join(repo, "README.md").lstrip("/")]
        elif repo in self.assets:
            target = self.assets[repo]
        if target is None:
            kind = "tree" if is_dir else "blob"
            out = f"{REPO_URL}/{kind}/main/{repo}" if repo else REPO_URL
            return out + ("#" + frag if frag else "")
        return target + ("#" + frag if frag else "")


def rewrite_tag(tag, link):
    def attr(m):
        name, q, val = m.group(1), m.group(2), m.group(3)
        return f"{name}={q}{html.escape(link(html.unescape(val)), quote=True)}{q}"
    return re.sub(r'\b(href|src)=(["\'])([^"\']*)\2', attr, tag)


def slug(text, seen):
    s = re.sub(r"[^\w\s-]", "", html.unescape(text).lower()).strip()
    s = re.sub(r"[\s_]+", "-", s) or "section"
    n, out = 1, s
    while out in seen:
        out = f"{s}-{n}"
        n += 1
    seen.add(out)
    return out


def inline(text, link):
    keep = []

    def stash(chunk):
        keep.append(chunk)
        return f"\x00{len(keep) - 1}\x00"

    text = re.sub(r"`([^`]+)`", lambda m: stash(f"<code>{html.escape(m.group(1))}</code>"), text)
    text = TAG_RE.sub(lambda m: stash(rewrite_tag(m.group(0), link)), text)
    text = html.escape(text, quote=False)

    def img_repl(m):
        return stash(f'<img src="{html.escape(link(html.unescape(m.group(2).strip())), quote=True)}" alt="{m.group(1)}">')

    def a_repl(m):
        label, href = m.group(1), html.unescape(m.group(2).strip())
        target = link(href)
        ext = ' target="_blank" rel="noopener"' if target.startswith("http") else ""
        return stash(f'<a href="{html.escape(target, quote=True)}"{ext}>{label}</a>')

    text = re.sub(r"!\[([^\]]*)\]\(([^)\s]+)\)", img_repl, text)
    text = re.sub(r"\[([^\]]+)\]\(([^)\s]+)\)", a_repl, text)
    text = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", text)
    text = re.sub(r"(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?![\w*])", r"<em>\1</em>", text)
    for _ in range(3):
        text = re.sub(r"\x00(\d+)\x00", lambda m: keep[int(m.group(1))], text)
    return text


def indent_of(line):
    return len(line) - len(line.lstrip(" "))


def starts_block(line):
    s = line.strip()
    return (not s or s.startswith("#") or FENCE_RE.match(line) or LIST_RE.match(line)
            or s.startswith(">") or s.startswith("|") or BLOCK_HTML_RE.match(line)
            or re.match(r"^(-{3,}|\*{3,})$", s))


class Renderer:
    def __init__(self, link):
        self.link = link
        self.seen = set()

    def render(self, text):
        text = text.replace("\r\n", "\n").expandtabs(4)
        return self.blocks(text.split("\n"))

    def blocks(self, lines):
        out, i, n = [], 0, len(lines)
        while i < n:
            line = lines[i]
            s = line.strip()
            if not s:
                i += 1
                continue
            m = FENCE_RE.match(line)
            if m:
                fence, lang, ind = m.group(2), m.group(3), len(m.group(1))
                i += 1
                code = []
                while i < n and not lines[i].strip().startswith(fence[:3]):
                    code.append(lines[i][ind:] if indent_of(lines[i]) >= ind else lines[i].lstrip(" "))
                    i += 1
                i += 1
                cls = f' class="lang-{lang}"' if lang else ""
                out.append(f"<pre><code{cls}>{html.escape(chr(10).join(code))}</code></pre>")
                continue
            m = re.match(r"^(#{1,6})\s+(.*?)\s*#*$", s)
            if m:
                level, body = len(m.group(1)), inline(m.group(2), self.link)
                hid = slug(re.sub(r"<[^>]+>", "", body), self.seen)
                out.append(f'<h{level} id="{hid}"><a class="anchor" href="#{hid}" aria-hidden="true">#</a>{body}</h{level}>')
                i += 1
                continue
            if re.match(r"^(-{3,}|\*{3,})$", s):
                out.append("<hr>")
                i += 1
                continue
            if s.startswith("|") and i + 1 < n and re.match(r"^\s*\|?\s*:?-{3,}", lines[i + 1]):
                rows = []
                while i < n and lines[i].strip().startswith("|"):
                    rows.append(lines[i].strip())
                    i += 1
                out.append(self.table(rows))
                continue
            if s.startswith(">"):
                quote = []
                while i < n and lines[i].strip().startswith(">"):
                    quote.append(re.sub(r"^\s*> ?", "", lines[i]))
                    i += 1
                out.append(f"<blockquote>{self.blocks(quote)}</blockquote>")
                continue
            if LIST_RE.match(line):
                html_list, i = self.list_block(lines, i)
                out.append(html_list)
                continue
            if BLOCK_HTML_RE.match(line):
                chunk = []
                while i < n and lines[i].strip():
                    t = lines[i].strip()
                    chunk.append(TAG_RE.sub(lambda mm: rewrite_tag(mm.group(0), self.link), t)
                                 if t.startswith("<") else inline(t, self.link))
                    i += 1
                out.append("\n".join(chunk))
                continue
            para = [s]
            i += 1
            while i < n and not starts_block(lines[i]):
                para.append(lines[i].strip())
                i += 1
            out.append(f'<p>{inline(" ".join(para), self.link)}</p>')
        return "\n".join(out)

    def table(self, rows):
        def cells(row):
            return [c.strip() for c in re.split(r"(?<!\\)\|", row.strip().strip("|"))]

        head, aligns = cells(rows[0]), cells(rows[1])
        al = [
            ' style="text-align:right"' if a.endswith(":") and not a.startswith(":")
            else ' style="text-align:center"' if a.startswith(":") and a.endswith(":") else ""
            for a in aligns
        ]
        th = "".join(f'<th{al[k] if k < len(al) else ""}>{inline(c, self.link)}</th>' for k, c in enumerate(head))
        body = []
        for r in rows[2:]:
            cs = cells(r)
            tds = "".join(
                f'<td{al[k] if k < len(al) else ""}>{inline(c.replace(chr(92) + "|", "|"), self.link)}</td>'
                for k, c in enumerate(cs)
            )
            body.append(f"<tr>{tds}</tr>")
        return f'<div class="table-wrap"><table><thead><tr>{th}</tr></thead><tbody>{"".join(body)}</tbody></table></div>'

    def list_block(self, lines, i):
        m = LIST_RE.match(lines[i])
        base = len(m.group(1))
        ordered = m.group(2)[0].isdigit()
        start = int(re.match(r"\d+", m.group(2)).group(0)) if ordered else 1
        items, n = [], len(lines)
        while i < n:
            m = LIST_RE.match(lines[i])
            if not m or len(m.group(1)) != base or m.group(2)[0].isdigit() != ordered:
                break
            col = len(m.group(0)) if m.group(3) else len(m.group(0)) + 1
            content = [lines[i][len(m.group(0)):]]
            i += 1
            blank = False
            while i < n:
                ln = lines[i]
                if not ln.strip():
                    content.append("")
                    blank = True
                    i += 1
                    continue
                if indent_of(ln) >= col:
                    content.append(ln[col:])
                elif blank or starts_block(ln):
                    break
                else:
                    content.append(ln.strip())
                blank = False
                i += 1
            while content and not content[-1].strip():
                content.pop()
            inner = self.blocks(content)
            if inner.startswith("<p>") and inner.endswith("</p>") and inner.count("<p>") == 1:
                inner = inner[3:-4]
            items.append(f"<li>{inner}</li>")
        tag = f'ol start="{start}"' if ordered and start != 1 else ("ol" if ordered else "ul")
        return f'<{tag}>{"".join(items)}</{"ol" if ordered else "ul"}>', i


CSS = """/* Generated by Documentation~/build_site.py */
:root{color-scheme:dark;--bg:#0d1014;--surface:#141920;--ink:#f1f1ee;--muted:#9aa3ad;--line:#252c35;--code-bg:#1a2028;--link:#6fd8f0;--accent:#43e5fb}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.6 -apple-system,BlinkMacSystemFont,"Segoe UI",Helvetica,Arial,sans-serif}
img{max-width:100%;height:auto;border-radius:12px}
a{color:var(--link);text-underline-offset:2px}
.wrap{max-width:920px;margin:0 auto;padding-inline:20px}
.top{border-bottom:1px solid var(--line);background:var(--surface)}
.top-row{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:8px 20px;padding-block:12px}
.brand{font:700 18px/1 ui-monospace,SFMono-Regular,Menlo,monospace;color:var(--ink);text-decoration:none;display:inline-flex;align-items:center;gap:10px}
.dot{width:12px;height:12px;border-radius:4px;background:linear-gradient(135deg,#fbc743,#62fb43 45%,#43e5fb 80%,#ff5fa2)}
.top nav{display:flex;flex-wrap:wrap;gap:6px 18px;font-size:15px}
.top nav a{color:var(--muted);text-decoration:none;padding-block:4px}
.top nav a:hover,.top nav a[aria-current="page"]{color:var(--ink)}
main{padding-block:28px 56px}
.prose>:first-child{margin-top:0}
.prose h1{font-size:clamp(1.7rem,3.6vw,2.2rem);line-height:1.2;margin:0 0 14px}
.prose h2{font-size:24px;line-height:1.25;margin:38px 0 12px;padding-top:6px}
.prose h3{font-size:19px;margin:26px 0 10px}
.prose h1,.prose h2,.prose h3{position:relative;scroll-margin-top:16px}
.anchor{position:absolute;left:-0.9em;color:var(--muted);text-decoration:none;opacity:0;padding-right:.2em}
h1:hover .anchor,h2:hover .anchor,h3:hover .anchor,.anchor:focus{opacity:1}
.prose p,.prose ul,.prose ol{margin:0 0 14px}
.prose ul,.prose ol{padding-left:1.4em}
.prose li{margin:4px 0}
.prose p[align="center"]{text-align:center}
.prose p[align="center"] img[src*="shields.io"]{border-radius:4px}
code{font:.88em/1.5 ui-monospace,SFMono-Regular,Menlo,monospace;background:var(--code-bg);padding:.12em .38em;border-radius:6px;overflow-wrap:anywhere}
pre{background:#090b0e;color:#f1f1ee;border:1px solid var(--line);padding:14px 16px;border-radius:12px;overflow-x:auto;margin:0 0 16px}
pre code{background:none;padding:0;font-size:14px;overflow-wrap:normal;white-space:pre}
.table-wrap{overflow-x:auto;margin:0 0 16px;border:1px solid var(--line);border-radius:12px;background:var(--surface)}
table{border-collapse:collapse;width:100%;font-size:15px}
th,td{text-align:left;vertical-align:top;padding:9px 12px;border-bottom:1px solid var(--line)}
tr:last-child td{border-bottom:0}
th{font-weight:600;background:var(--code-bg)}
details{background:var(--surface);border:1px solid var(--line);border-radius:12px;margin:0 0 14px;padding:0 18px}
details>summary{cursor:pointer;margin:0 -18px;padding:13px 18px;list-style:none;font-weight:600}
details>summary::-webkit-details-marker{display:none}
details[open]>summary{border-bottom:1px solid var(--line);margin-bottom:14px}
.foot{border-top:1px solid var(--line);color:var(--muted);font-size:14px}
.foot p{margin:0;padding-block:22px}
.foot a{color:var(--muted)}
@media (max-width:560px){.anchor{display:none}}
"""

FAVICON = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><rect width="64" height="64" rx="14" fill="#0d1014"/><rect x="12" y="42" width="40" height="5" rx="2.5" fill="#43e5fb"/><text x="32" y="34" text-anchor="middle" font-family="ui-monospace,Menlo,monospace" font-size="22" font-weight="700" fill="#f1f1ee">lib</text></svg>\n'


def wrap_page(title, desc, body, current, canonical):
    nav = [
        ("Home", "index.html", "home"),
        ("Guides", "guides.html", "guides"),
        ("All Pages", "https://drawcode.github.io/", "hub"),
        ("GitHub", REPO_URL, "gh"),
    ]
    nav_html = "".join(
        f'<a href="{h}"'
        + (' aria-current="page"' if k == current else "")
        + (' target="_blank" rel="noopener"' if h.startswith("http") else "")
        + f">{t}</a>"
        for t, h, k in nav
    )
    return f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{html.escape(title)}</title>
<meta name="description" content="{html.escape(desc, quote=True)}">
<link rel="canonical" href="{html.escape(SITE_URL + canonical, quote=True)}">
<meta name="theme-color" content="#0d1014">
<link rel="icon" href="favicon.svg" type="image/svg+xml">
<link rel="stylesheet" href="site.css">
<!-- Google Tag Manager (gtm.js) -->
<script>
window.dataLayer = window.dataLayer || [];
dataLayer.push({{site_brand:"drawcode",host_type:"github-pages",site_category:"lib",site_project:"{REPO_NAME}"}});
function gtag(){{dataLayer.push(arguments);}}
gtag("js", new Date());
gtag("set", {{site_brand:"drawcode",host_type:"github-pages",site_category:"lib",site_project:"{REPO_NAME}"}});
</script>
<script async src="https://www.googletagmanager.com/gtm.js?id={GTM_ID}"></script>
</head>
<body>
<header class="top">
  <div class="wrap top-row">
    <a class="brand" href="index.html"><span class="dot" aria-hidden="true"></span>{REPO_NAME}</a>
    <nav aria-label="Site">{nav_html}</nav>
  </div>
</header>
<main class="wrap">
<div class="prose">
{body}
</div>
</main>
<footer class="foot">
  <div class="wrap">
    <p>Made by <a href="https://drawcode.com">drawcode</a>, <a href="https://drawk.com">drawk</a> and <a href="https://drawlabs.com">drawlabs</a> · <a href="{REPO_URL}" target="_blank" rel="noopener">Source on GitHub</a></p>
  </div>
</footer>
</body>
</html>
"""


def build(out_dir):
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    pages = {"README.md": "index.html", "Documentation~/README.md": "guides.html"}
    guides = sorted(p for p in DOCS_DIR.glob("*.md") if p.name != "README.md")
    for p in guides:
        pages[f"Documentation~/{p.name}"] = f"{p.stem}.html"

    assets = {}
    img_dir = DOCS_DIR / "images"
    if img_dir.is_dir():
        for p in sorted(img_dir.rglob("*")):
            if p.is_file():
                rel_img = p.relative_to(DOCS_DIR).as_posix()
                assets[f"Documentation~/{rel_img}"] = rel_img
                dest = out_dir / rel_img
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(p, dest)

    (out_dir / "site.css").write_text(CSS, encoding="utf-8")
    (out_dir / "favicon.svg").write_text(FAVICON, encoding="utf-8")
    (out_dir / ".nojekyll").write_text("", encoding="utf-8")

    written = []
    for src_rel, dest_name in pages.items():
        src_path = ROOT / src_rel
        md = src_path.read_text(encoding="utf-8")
        link = Linker(src_rel, pages, assets)
        body = Renderer(link).render(md)
        title = SITE_TITLE if dest_name == "index.html" else f"{src_path.stem.replace('-', ' ').title()} · {REPO_NAME}"
        current = "home" if dest_name == "index.html" else "guides"
        canon = "" if dest_name == "index.html" else dest_name
        (out_dir / dest_name).write_text(wrap_page(title, SITE_DESC, body, current, canon), encoding="utf-8")
        written.append(dest_name)

    urls = [""] + [w for w in sorted(written) if w != "index.html"]
    sitemap = '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n' + "".join(
        f"  <url><loc>{SITE_URL}{u}</loc></url>\n" for u in urls
    ) + "</urlset>\n"
    (out_dir / "sitemap.xml").write_text(sitemap, encoding="utf-8")
    return written


def check_links(out_dir):
    bad = []
    for html_file in sorted(out_dir.rglob("*.html")):
        text = html_file.read_text(encoding="utf-8")
        for m in re.finditer(r'\b(?:href|src)="([^"]+)"', text):
            url = html.unescape(m.group(1))
            if re.match(r"^[a-z][a-z0-9+.-]*:|^//|^#", url, re.I):
                continue
            target = url.partition("#")[0]
            if not target:
                continue
            p = (html_file.parent / target).resolve()
            if not p.is_file():
                bad.append((html_file.name, url))
    return bad


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=str(ROOT / "dist"))
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args()
    out_dir = Path(args.out).resolve()
    pages = build(out_dir)
    bad = check_links(out_dir) if args.check else []
    print(f"built {len(pages)} pages in {out_dir}")
    if bad:
        for page, link in bad:
            print(f"broken link: {page} -> {link}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
