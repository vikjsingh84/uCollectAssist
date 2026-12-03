/* Admin panel behaviour: sidebar toggle, confirmations, local times, live indexing status, z.ai test, playground. */
(function () {
    "use strict";

    var tokenMeta = document.querySelector('meta[name="csrf-token"]');
    var csrf = tokenMeta ? tokenMeta.content : "";

    function post(url, body) {
        return fetch(url, {
            method: "POST",
            headers: { "Content-Type": "application/json", "RequestVerificationToken": csrf },
            body: body ? JSON.stringify(body) : null
        }).then(function (r) { return r.json(); });
    }

    function el(tag, cls, text) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        return e;
    }

    function localTime(iso) {
        if (!iso) return "";
        var d = new Date(iso.endsWith("Z") || /[+-]\d\d:\d\d$/.test(iso) ? iso : iso + "Z");
        return isNaN(d) ? iso : d.toLocaleString();
    }

    /* Sidebar on small screens */
    var toggle = document.querySelector("[data-sidebar-toggle]");
    if (toggle) toggle.addEventListener("click", function () {
        document.getElementById("sidebar").classList.toggle("is-open");
    });

    /* Confirm before destructive submits (forms or buttons with data-confirm) */
    document.addEventListener("submit", function (e) {
        var src = e.submitter && e.submitter.hasAttribute("data-confirm") ? e.submitter : e.target;
        var msg = src.getAttribute && src.getAttribute("data-confirm");
        if (msg && !window.confirm(msg)) e.preventDefault();
    });

    /* Close open "..." menus when clicking elsewhere */
    document.addEventListener("click", function (e) {
        document.querySelectorAll("details.menu[open]").forEach(function (d) {
            if (!d.contains(e.target)) d.removeAttribute("open");
        });
    });

    /* Show stored UTC times in the browser's local time */
    document.querySelectorAll("[data-utc]").forEach(function (n) {
        var v = n.getAttribute("data-utc");
        if (v) n.textContent = localTime(v);
    });

    /* ---------- Live indexing / service status ---------- */
    var panels = document.querySelectorAll("[data-ingestion]");
    var llamaBadge = document.querySelector("[data-llama-state]");
    var wasRunning = null;

    function renderIngestion(s) {
        panels.forEach(function (p) {
            var state = p.querySelector("[data-ing-state]");
            state.textContent = s.running ? "Running" + (s.queued ? " (+" + s.queued + " queued)" : "") : "Idle";
            state.className = "badge" + (s.running ? " badge--warn" : "");
            p.querySelector("[data-ing-cancel]").hidden = !s.running;

            var pct = s.total > 0 ? Math.min(100, Math.round(s.processed * 100 / s.total)) : (s.running ? 5 : 0);
            p.querySelector("[data-ing-bar]").style.width = pct + "%";

            ["processed", "added", "updated", "unchanged", "failed", "removed"].forEach(function (k) {
                var v = s[k];
                if (k === "processed" && s.total) v = s.processed + " / " + s.total;
                p.querySelector('[data-ing="' + k + '"]').textContent = v;
            });

            var current = p.querySelector("[data-ing-current]");
            if (s.running) current.textContent = (s.currentSource || s.job || "") + (s.currentUrl ? " — " + s.currentUrl : "");
            else if (s.finishedAt) current.textContent = "Last run finished " + localTime(s.finishedAt) + (s.job ? " (" + s.job + ")" : "");
            else current.textContent = "No indexing has run since the app started.";

            var log = p.querySelector("[data-ing-log]");
            log.innerHTML = "";
            (s.log || []).forEach(function (l) {
                var li = el("li", "log__" + (l.level || "info").toLowerCase());
                li.appendChild(el("time", null, new Date(l.at.endsWith("Z") ? l.at : l.at + "Z").toLocaleTimeString()));
                li.appendChild(document.createTextNode(" " + l.message));
                log.appendChild(li);
            });
        });

        // Reload the page once a run finishes so counts and statuses refresh.
        if (wasRunning === true && !s.running && document.querySelector("[data-reload-on-finish]")) location.reload();
        wasRunning = s.running;
    }

    function renderLlama(l) {
        if (!llamaBadge) return;
        llamaBadge.textContent = l.state;
        var ok = l.state === "Ready" || l.state === "External";
        llamaBadge.className = "badge " + (ok ? "badge--ok" : l.state === "Failed" ? "badge--error" : "badge--warn");
    }

    function poll() {
        fetch("/admin/dashboard/status", { headers: { "Accept": "application/json" } })
            .then(function (r) { return r.ok ? r.json() : null; })
            .then(function (d) {
                if (!d) return;
                renderIngestion(d.ingestion);
                renderLlama(d.llama);
                setTimeout(poll, d.ingestion.running ? 1500 : 5000);
            })
            .catch(function () { setTimeout(poll, 10000); });
    }
    if (panels.length || llamaBadge) poll();

    /* llama-server output (dashboard) */
    var llamaLog = document.querySelector("[data-llama-log]");
    if (llamaLog) {
        llamaLog.closest("details").addEventListener("toggle", function () {
            if (!this.open) return;
            fetch("/admin/dashboard/llamalog").then(function (r) { return r.json(); }).then(function (lines) {
                llamaLog.textContent = lines.length ? lines.join("\n") : "(no output yet)";
                llamaLog.scrollTop = llamaLog.scrollHeight;
            });
        });
    }

    /* z.ai connection test */
    var testBtn = document.querySelector("[data-test-zai]");
    if (testBtn) testBtn.addEventListener("click", function () {
        var out = document.querySelector("[data-test-zai-result]");
        testBtn.disabled = true;
        out.className = "small muted";
        out.textContent = "Testing…";
        post("/admin/dashboard/testzai").then(function (r) {
            out.className = "small " + (r.ok ? "good" : "bad");
            out.textContent = r.message;
        }).catch(function () {
            out.className = "small bad";
            out.textContent = "Request failed.";
        }).finally(function () { testBtn.disabled = false; });
    });

    /* ---------- Playground ---------- */
    var pg = document.querySelector("[data-playground]");
    if (pg) pg.addEventListener("submit", function (e) {
        e.preventDefault();
        var q = pg.question.value.trim();
        if (!q) return;
        var btn = pg.querySelector("button");
        var result = document.querySelector("[data-playground-result]");
        var summary = result.querySelector("[data-pg-summary]");
        var hits = result.querySelector("[data-pg-hits]");
        var prompt = result.querySelector("[data-pg-prompt]");
        btn.disabled = true;

        post("/admin/playground/retrieve", { question: q }).then(function (r) {
            result.hidden = false;
            hits.innerHTML = "";
            prompt.innerHTML = "";
            if (r.error) {
                summary.className = "small bad";
                summary.textContent = r.error;
                return;
            }
            summary.className = "small muted";
            summary.textContent = r.hits.length + " excerpt(s) above the minimum score " + r.minScore +
                " · best score " + r.topScore.toFixed(3) + " · " + r.ms + " ms" +
                (r.hits.length ? "" : " — the assistant would show the not-found message.");

            r.hits.forEach(function (h, i) {
                var box = el("section", "panel chunk");
                var head = el("div", "chunk__head");
                head.appendChild(el("span", "badge", "[" + (i + 1) + "]"));
                head.appendChild(el("span", "badge " + (h.score >= 0.6 ? "badge--ok" : h.score >= r.minScore ? "badge--warn" : "badge--error"), h.score.toFixed(3)));
                var a = el("a", null, h.title + (h.heading ? " › " + h.heading : ""));
                a.href = h.url; a.target = "_blank"; a.rel = "noopener";
                head.appendChild(a);
                box.appendChild(head);
                box.appendChild(el("pre", "chunk__text", h.text));
                hits.appendChild(box);
            });

            r.prompt.forEach(function (m) {
                prompt.appendChild(el("h4", "prompt__role", m.role));
                prompt.appendChild(el("pre", "chunk__text", m.content));
            });
        }).catch(function () {
            result.hidden = false;
            summary.className = "small bad";
            summary.textContent = "Request failed. Is the session still signed in?";
        }).finally(function () { btn.disabled = false; });
    });
})();
