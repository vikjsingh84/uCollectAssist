/* Front-end chat: posts the question to /api/ask and renders the streamed (Server-Sent Events) answer. */
(function () {
    "use strict";

    var form = document.getElementById("askForm");
    var input = document.getElementById("askInput");
    var button = document.getElementById("askButton");
    var thread = document.getElementById("chatThread");
    var empty = document.getElementById("chatEmpty");
    var actions = document.getElementById("chatActions");
    var tplUser = document.getElementById("tplUser");
    var tplAssistant = document.getElementById("tplAssistant");

    var history = [];   // [{ role, content }] sent with follow-up questions
    var busy = false;
    var controller = null;

    function autoGrow() {
        input.style.height = "auto";
        input.style.height = Math.min(input.scrollHeight, 200) + "px";
    }

    input.addEventListener("input", autoGrow);
    input.addEventListener("keydown", function (e) {
        if (e.key === "Enter" && !e.shiftKey) {
            e.preventDefault();
            form.requestSubmit();
        }
    });

    form.addEventListener("submit", function (e) {
        e.preventDefault();
        var q = input.value.trim();
        if (!q || busy) return;
        input.value = "";
        autoGrow();
        ask(q);
    });

    document.querySelectorAll("[data-question]").forEach(function (b) {
        b.addEventListener("click", function () { ask(b.getAttribute("data-question")); });
    });

    document.getElementById("newChat").addEventListener("click", function () {
        if (controller) controller.abort();
        history = [];
        thread.innerHTML = "";
        empty.hidden = false;
        actions.hidden = true;
        input.focus();
    });

    function setBusy(b) {
        busy = b;
        button.disabled = b;
        button.textContent = b ? "…" : "Ask";
    }

    function ask(question) {
        empty.hidden = true;
        actions.hidden = false;

        var userEl = tplUser.content.firstElementChild.cloneNode(true);
        userEl.querySelector(".msg__bubble").textContent = question;
        thread.appendChild(userEl);

        var el = tplAssistant.content.firstElementChild.cloneNode(true);
        thread.appendChild(el);
        userEl.scrollIntoView({ behavior: "smooth", block: "start" });

        var content = el.querySelector(".msg__content");
        var sourcesBox = el.querySelector(".msg__sources");
        var sourcesList = el.querySelector(".sources");
        var feedback = el.querySelector(".msg__feedback");

        var text = "";
        var sources = [];
        var errorMessage = null;
        var rendered = false;

        function draw() {
            rendered = true;
            content.innerHTML = MiniMarkdown.render(text, sources) || "";
        }

        var priorHistory = history.slice(-6);
        setBusy(true);
        controller = new AbortController();

        fetch("/api/ask", {
            method: "POST",
            headers: { "Content-Type": "application/json", "Accept": "text/event-stream" },
            body: JSON.stringify({ question: question, history: priorHistory }),
            signal: controller.signal
        }).then(function (resp) {
            if (!resp.ok || !resp.body) throw new Error("HTTP " + resp.status);
            return readEvents(resp.body, function (event, data) {
                switch (event) {
                    case "sources":
                        sources = data || [];
                        renderSources(sourcesList, sources);
                        break;
                    case "token":
                        text += data.text;
                        draw();
                        break;
                    case "error":
                        errorMessage = data.message;
                        break;
                    case "done":
                        if (data.id) {
                            feedback.hidden = false;
                            wireFeedback(feedback, data.id);
                        }
                        break;
                }
            });
        }).catch(function (err) {
            if (err.name !== "AbortError") errorMessage = "Could not reach the assistant. Please check your connection and try again.";
        }).finally(function () {
            if (!rendered) content.innerHTML = "";
            if (errorMessage) {
                var p = document.createElement("p");
                p.className = "msg__error";
                p.textContent = errorMessage;
                content.appendChild(p);
            }
            sourcesBox.hidden = sources.length === 0 || !text;
            if (text) {
                history.push({ role: "user", content: question });
                history.push({ role: "assistant", content: text });
            }
            setBusy(false);
            controller = null;
            input.focus();
        });
    }

    /* Reads a text/event-stream body and calls onEvent(name, parsedJson) for each event. */
    function readEvents(body, onEvent) {
        var reader = body.getReader();
        var decoder = new TextDecoder();
        var buffer = "";

        function handleBlock(block) {
            var event = "message", data = [];
            block.split("\n").forEach(function (line) {
                if (line.indexOf("event:") === 0) event = line.slice(6).trim();
                else if (line.indexOf("data:") === 0) data.push(line.slice(5).replace(/^ /, ""));
            });
            if (!data.length) return;
            try { onEvent(event, JSON.parse(data.join("\n"))); } catch (e) { /* ignore malformed event */ }
        }

        function pump() {
            return reader.read().then(function (r) {
                if (r.done) {
                    if (buffer.trim()) handleBlock(buffer);
                    return;
                }
                buffer += decoder.decode(r.value, { stream: true });
                var idx;
                while ((idx = buffer.indexOf("\n\n")) >= 0) {
                    handleBlock(buffer.slice(0, idx));
                    buffer = buffer.slice(idx + 2);
                }
                return pump();
            });
        }
        return pump();
    }

    function renderSources(list, sources) {
        list.innerHTML = "";
        sources.forEach(function (s) {
            var li = document.createElement("li");
            var a = document.createElement("a");
            a.href = s.url;
            a.target = "_blank";
            a.rel = "noopener";
            a.textContent = s.title;
            li.appendChild(a);
            if (s.heading) {
                var span = document.createElement("span");
                span.className = "sources__heading";
                span.textContent = s.heading;
                li.appendChild(span);
            }
            list.appendChild(li);
        });
    }

    function wireFeedback(box, id) {
        box.querySelectorAll(".rate").forEach(function (b) {
            b.addEventListener("click", function () {
                fetch("/api/feedback", {
                    method: "POST",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({ id: id, value: Number(b.getAttribute("data-value")) })
                }).catch(function () { /* feedback is best effort */ });
                box.querySelectorAll(".rate").forEach(function (x) { x.hidden = true; });
                box.querySelector("span").hidden = true;
                box.querySelector(".msg__thanks").hidden = false;
            });
        });
    }

    input.focus();
})();
