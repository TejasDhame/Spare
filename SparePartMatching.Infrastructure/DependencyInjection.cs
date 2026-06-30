using Microsoft.Extensions.DependencyInjection;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Infrastructure.Services;

namespace SparePartMatching.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IEmbeddingService, EmbeddingService>();
        services.AddSingleton<IFaissSearchService, FaissSearchService>();
        services.AddSingleton<IEmbeddingIndexService, EmbeddingIndexService>();
        services.AddSingleton<IExcelService, ExcelService>();
        return services;
    }
}
