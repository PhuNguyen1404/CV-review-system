namespace CvReview.Api.Features;

public static class UseCaseRegistration
{
    public static IServiceCollection AddUseCases(this IServiceCollection services)
    {
        var useCases = typeof(Program).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IUseCase).IsAssignableFrom(t));

        foreach (var type in useCases)
        {
            services.AddScoped(type);
        }

        return services;
    }
}
