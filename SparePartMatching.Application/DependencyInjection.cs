using Microsoft.Extensions.DependencyInjection;
using SparePartMatching.Application.Services;
using SparePartMatching.Core.Interfaces;

namespace SparePartMatching.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<ITextProcessingService, TextProcessingService>();
        services.AddSingleton<IScoringService, ScoringService>();
        services.AddSingleton<ISpareMatchingService, SpareMatchingService>();
        services.AddSingleton<IExactSpareMatchingService, ExactSpareMatchingService>();
        return services;
    }
}
