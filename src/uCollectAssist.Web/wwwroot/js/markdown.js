/*
 * Small, safe Markdown renderer for assistant answers.
 * All text is HTML-escaped first; only the constructs below are turned into markup:
 * headings, paragraphs, ordered/unordered lists, fenced code, inline code, bold, italic,
 * links (http/https only) and citations like [1] (linked to the answer's sources).
 */
(function (global) {
    "use strict";

    function escapeHtml(s) {
        return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
                .replace(/"/g, "&quot;").replace(/'/g, "&#39;");
    }

    function inline(text, sources) {
        var codes = [];
        var out = escapeHtml(text).replace(/`([^`]+)`/g, function (_, code) {
            codes.push("<code>" + code + "</code>");
            return "\u0000" + (codes.length - 1) + "\u0000";
        });

        out = out
            .replace(/\[([^\]]+)\]\((https?:\/\/[^\s)]+)\)/g, '<a href="$2" target="_blank" rel="noopener">$1</a>')
            .replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>")
            .replace(/__([^_]+)__/g, "<strong>$1</strong>")
            .replace(/(^|[^*])\*([^*\s][^*]*)\*/g, "$1<em>$2</em>")
            .replace(/(^|[^\w])_([^_\s][^_]*)_(?!\w)/g, "$1<em>$2</em>")
            .replace(/\[(\d{1,2})\]/g, function (m, n) {
                var src = sources && sources[Number(n) - 1];
                if (!src) return m;
                return '<a class="cite" href="' + escapeHtml(src.url) + '" target="_blank" rel="noopener" title="' +
                       escapeHtml(src.title) + '">' + n + "</a>";
            });

        return out.replace(/\u0000(\d+)\u0000/g, function (_, i) { return codes[Number(i)]; });
    }

    function render(markdown, sources) {
        var lines = markdown.replace(/\r\n?/g, "\n").split("\n");
        var html = [];
        var para = [];
        var list = null; // { type: "ul" | "ol", items: [] }
        var inCode = false, code = [];

        function flushPara() {
            if (para.length) { html.push("<p>" + inline(para.join(" "), sources) + "</p>"); para = []; }
        }
        function listHtml(l) {
            return "<" + l.type + ">" + l.items.map(function (i) {
                return "<li>" + inline(i.text, sources) + (i.sub ? listHtml(i.sub) : "") + "</li>";
            }).join("") + "</" + l.type + ">";
        }
        function flushList() {
            if (list) { html.push(listHtml(list)); list = null; }
        }
        /* Adds a list item; an indented item under an existing list becomes a sub-list of the last item. */
        function addItem(type, text, indent) {
            flushPara();
            if (list && indent >= 2 && list.items.length) {
                var last = list.items[list.items.length - 1];
                if (!last.sub || last.sub.type !== type) last.sub = { type: type, items: [] };
                last.sub.items.push({ text: text });
                return;
            }
            if (!list || list.type !== type) { flushList(); list = { type: type, items: [] }; }
            list.items.push({ text: text });
        }

        lines.forEach(function (line) {
            if (/^\s*```/.test(line)) {
                if (inCode) {
                    html.push("<pre><code>" + escapeHtml(code.join("\n")) + "</code></pre>");
                    code = []; inCode = false;
                } else {
                    flushPara(); flushList(); inCode = true;
                }
                return;
            }
            if (inCode) { code.push(line); return; }

            var m;
            if (!line.trim()) { flushPara(); flushList(); return; }
            if ((m = /^(#{1,4})\s+(.*)$/.exec(line))) {
                flushPara(); flushList();
                var level = Math.min(m[1].length + 2, 6); // keep answer headings small
                html.push("<h" + level + ">" + inline(m[2], sources) + "</h" + level + ">");
                return;
            }
            if ((m = /^(\s*)[-*+]\s+(.*)$/.exec(line))) { addItem("ul", m[2], m[1].length); return; }
            if ((m = /^(\s*)\d+[.)]\s+(.*)$/.exec(line))) { addItem("ol", m[2], m[1].length); return; }
            if (list && /^\s{2,}\S/.test(line)) { // continuation of the last list item
                var item = list.items[list.items.length - 1];
                if (item.sub) item = item.sub.items[item.sub.items.length - 1];
                item.text += " " + line.trim();
                return;
            }
            flushList();
            para.push(line.trim());
        });

        if (inCode) html.push("<pre><code>" + escapeHtml(code.join("\n")) + "</code></pre>");
        flushPara(); flushList();
        return html.join("\n");
    }

    global.MiniMarkdown = { render: render, escapeHtml: escapeHtml };
})(window);
