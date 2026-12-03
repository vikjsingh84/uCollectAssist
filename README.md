# uCollectAssist

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC-512BD4?logo=dotnet)
![SQLite](https://img.shields.io/badge/SQLite-vectors-003B57?logo=sqlite)
![llama.cpp](https://img.shields.io/badge/llama.cpp-embeddings-1E293B)
![OpenAI-compatible](https://img.shields.io/badge/LLM-OpenAI--compatible-0EA5E9)

A RAG-powered question-answering assistant for **uCollect**. It answers user questions from the uCollect knowledge base (`https://ucollect.helpscoutdocs.com`) and any additional URLs configured in the admin panel.

## Features

- **Local Embeddings:** Runs `llama.cpp` (`llama-server.exe`) with `Qwen3-Embedding-0.6B-Q8_0.gguf` as a managed child process (auto-started and stopped with the app, or reuses an existing instance).
- **Streaming Answers:** Connects to any OpenAI-compatible chat completions API and streams responses to the browser.
- **SQLite Storage:** Stores sources, crawled pages, text chunks with embedding vectors, settings, admin users, and question logs in `data/uCollectAssist.db`.
- **Admin Panel (`/admin`):**
  - **Dashboard:** Counts, embedding-server & LLM API status (with connection test), and live indexing progress.
  - **Sources:** Add URL sources (Sitemap, Crawl links, or Single page), index, full rebuild, clear, and delete. Re-indexing only re-embeds changed pages and removes 404/410 pages.
  - **Documents:** Browse indexed pages and their chunks.
  - **Playground:** Inspect retrieved chunks and the exact prompt sent to the model.
  - **Question Log:** View questions, answers, scores, and user feedback; filter by unanswered or not helpful.
  - **RAG Settings:** Configure Top K, minimum score, chunk size/overlap, temperature, system prompt, and front-end texts.
  - **Admin Users:** Add admins and change passwords.
- **Self-Contained Deployment:** Embeds `wwwroot` assets into the assembly and publishes to a single `uCollectAssist.exe` (`win-x64`).

## Tech Stack

- **Backend:** ASP.NET Core MVC (.NET 10), Dapper, `Microsoft.Data.Sqlite`, AngleSharp
- **Frontend:** Razor Views, hand-written CSS, vanilla JavaScript
- **Embeddings:** `llama.cpp` (`llama-server.exe`) + `Qwen3-Embedding-0.6B-Q8_0.gguf`
- **LLM:** Any OpenAI-compatible chat completions API

## Project Structure

```text
uCollectAssist.slnx
src/
  uCollectAssist.Core/        # Data access, crawler/chunker, llama host, LLM client, RAG service
  uCollectAssist.Web/         # ASP.NET Core MVC app, Admin area, Razor views, embedded wwwroot
llama/                        # (Not in git) llama-server.exe, DLLs, and models/
data/                         # (Not in git) SQLite DB & DataProtection keys, created on first run
```

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- `llama.cpp` Windows binaries (`llama-server.exe` and its DLLs) placed in `llama/`
- Embedding model `Qwen3-Embedding-0.6B-Q8_0.gguf` placed in `llama/models/`
- An API key and endpoint for an **OpenAI-compatible** chat model

## Getting Started (Development)

1. **Clone the repository:**
   ```bash
   git clone https://github.com/vikjsingh84/uCollectAssist.git
   cd uCollectAssist
   ```

2. **Add `llama.cpp` and the embedding model** (ignored by git):
   ```text
   llama/
     llama-server.exe (+ its DLLs)
     models/
       Qwen3-Embedding-0.6B-Q8_0.gguf
   ```

3. **Configure `src/uCollectAssist.Web/appsettings.json`:**
   Set your OpenAI-compatible `BaseUrl`, `Model`, and `ApiKey` under the `Zai` section (do not commit your real API key to source control).

4. **Restore and run:**
   ```bash
   dotnet restore
   dotnet run --project src/uCollectAssist.Web
   ```

5. **First-run setup:**
   - Open `http://localhost:5080/admin` to create the initial admin username and password.
   - Go to **Sources** and click **Index** on **uCollect Knowledge Base**.
   - Open `http://localhost:5080/` and ask a question.

## Configuration (`appsettings.json`)

| Setting | Description | Default |
| --- | --- | --- |
| `Urls` | Listening address (`http://0.0.0.0:5080` to allow external machines) | `http://localhost:5080` |
| `Zai:BaseUrl` | OpenAI-compatible API base URL | `—` |
| `Zai:Model` | OpenAI-compatible chat model ID | `—` |
| `Zai:ApiKey` | API key for the OpenAI-compatible endpoint (picked up without restarting) | — |
| `Zai:EnableThinking` | Enable model thinking mode (if supported by the model) | `false` |
| `Zai:TimeoutSeconds` | HTTP timeout for LLM requests | `120` |
| `Llama:AutoStart` | Auto-start `llama-server.exe` (reuses server if already running on port) | `true` |
| `Llama:Folder` | Folder containing `llama-server.exe` (searched next to exe, then parent folders) | `llama` |
| `Llama:Model` | Model path relative to `Llama:Folder` (or absolute path) | `models/Qwen3-Embedding-0.6B-Q8_0.gguf` |
| `Llama:Port` | Port for `llama-server.exe` | `8081` |
| `Llama:Threads` | CPU threads (`0` = auto) | `0` |
| `Llama:ExtraArgs` | Additional CLI arguments for `llama-server.exe` | `""` |
| `Storage:DataFolder` | Folder for SQLite DB and DataProtection keys | `data` |
| `Storage:DatabaseFile` | SQLite database filename | `uCollectAssist.db` |

## Publishing

```bash
dotnet publish src/uCollectAssist.Web -c Release -o publish
```

Publishing produces a self-contained single-file `uCollectAssist.exe` (`win-x64`) alongside `appsettings.json`. Copy the `llama/` folder next to `uCollectAssist.exe`:

```text
publish/
  uCollectAssist.exe
  appsettings.json        <- put your OpenAI-compatible endpoint & API key here
  llama/
    llama-server.exe (+ its DLLs)
    models/Qwen3-Embedding-0.6B-Q8_0.gguf
  data/                   <- created on first run
```
