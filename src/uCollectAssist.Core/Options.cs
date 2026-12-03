namespace uCollectAssist.Core;

/// <summary>z.ai (GLM) chat completion settings, bound from the "Zai" section of appsettings.json.</summary>
public sealed class ZaiOptions
{
    public const string Section = "Zai";

    public string BaseUrl { get; set; } = "https://api.z.ai/api/paas/v4/";
    public string Model { get; set; } = "glm-4.5-flash";
    public string ApiKey { get; set; } = "";
    /// <summary>GLM-4.5 models "think" before answering by default. Disabled for faster support answers.</summary>
    public bool EnableThinking { get; set; } = false;
    public int TimeoutSeconds { get; set; } = 120;
}

/// <summary>Local llama.cpp embedding server settings, bound from the "Llama" section.</summary>
public sealed class LlamaOptions
{
    public const string Section = "Llama";

    /// <summary>Start llama-server automatically with the app. Set false to use an already running server.</summary>
    public bool AutoStart { get; set; } = true;
    /// <summary>Folder that contains llama-server.exe, relative to the exe or absolute.</summary>
    public string Folder { get; set; } = "llama";
    public string ServerExecutable { get; set; } = "llama-server.exe";
    /// <summary>Model path, relative to <see cref="Folder"/> or absolute.</summary>
    public string Model { get; set; } = "models/Qwen3-Embedding-0.6B-Q8_0.gguf";
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 8081;
    public int ContextSize { get; set; } = 8192;
    public int Parallel { get; set; } = 4;
    public int BatchSize { get; set; } = 2048;
    /// <summary>0 = let llama.cpp decide.</summary>
    public int Threads { get; set; } = 0;
    public string ExtraArgs { get; set; } = "";
    public int StartupTimeoutSeconds { get; set; } = 120;
    /// <summary>Texts sent per embedding request.</summary>
    public int EmbeddingBatch { get; set; } = 8;
    /// <summary>Qwen3-Embedding is instruction-aware: queries get this instruction, documents are embedded as-is.</summary>
    public string QueryInstruction { get; set; } =
        "Given a user question about the uCollect application, retrieve support documentation passages that answer the question";

    public string BaseUrl => $"http://{Host}:{Port}/";
}

/// <summary>Where the SQLite database and app data live, bound from the "Storage" section.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>Relative to the exe or absolute.</summary>
    public string DataFolder { get; set; } = "data";
    public string DatabaseFile { get; set; } = "uCollectAssist.db";
}
