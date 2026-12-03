using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Ingestion;
using uCollectAssist.Core.Llama;
using uCollectAssist.Core.Llm;
using uCollectAssist.Core.Rag;

namespace uCollectAssist.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddUCollectAssist(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<ZaiOptions>(config.GetSection(ZaiOptions.Section));
        services.Configure<LlamaOptions>(config.GetSection(LlamaOptions.Section));
        services.Configure<StorageOptions>(config.GetSection(StorageOptions.Section));

        services.AddSingleton<Database>();
        services.AddSingleton<VectorIndex>();
        services.AddSingleton<IngestionStatus>();

        services.AddHttpClient();
        services.AddHttpClient<LlamaEmbedder>(c => c.Timeout = TimeSpan.FromMinutes(5));
        services.AddHttpClient<ZaiChatClient>(c => c.Timeout = Timeout.InfiniteTimeSpan); // per-request timeout in the client
        services.AddHttpClient<Crawler>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(30);
                c.DefaultRequestHeaders.UserAgent.ParseAdd(Crawler.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
            });

        // Typed clients are transient; the hosted/singleton services below need one instance each.
        services.AddSingleton<LlamaServerHost>();
        services.AddHostedService(sp => sp.GetRequiredService<LlamaServerHost>());

        services.AddSingleton(sp =>
        {
            var factory = sp.GetRequiredService<IHttpClientFactory>();
            var crawler = ActivatorUtilities.CreateInstance<Crawler>(sp, factory.CreateClient(nameof(Crawler)));
            var embedder = ActivatorUtilities.CreateInstance<LlamaEmbedder>(sp, factory.CreateClient(nameof(LlamaEmbedder)));
            return ActivatorUtilities.CreateInstance<IngestionService>(sp, crawler, embedder);
        });
        services.AddHostedService(sp => sp.GetRequiredService<IngestionService>());

        services.AddScoped<RagService>();
        return services;
    }
}
