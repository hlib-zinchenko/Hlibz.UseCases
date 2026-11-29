namespace Hlibz.UseCases.Tests;

public sealed class FilterErrorsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ErrorsOf_WithNoFilters_ListsDeclaredErrorsThenValidation()
    {
        using ServiceProvider provider = Services.Build();
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        IReadOnlyList<Type> errors = catalog.ErrorsOf(catalog.Find(typeof(RenameCityCommand))!);

        Assert.Equal(
            [.. ErrorSetDescriptor.For(typeof(RenameCityError)).ErrorTypes, typeof(ValidationFailed)],
            errors);
    }

    [Fact]
    public void ErrorsOf_WithUseCaseThatCanNotFail_IsEmpty()
    {
        using ServiceProvider provider = Services.Build();
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        Assert.Empty(catalog.ErrorsOf(catalog.Find(typeof(PingQuery))!));
    }

    [Fact]
    public void ErrorsOf_WithFilterDeclaringErrorsPerUseCase_AddsThemWhereDeclared()
    {
        using ServiceProvider provider = Services.Build(services => services.AddUseCaseFilter<ForbiddingFilter>(
            useCase => useCase.UseCaseType == typeof(DeleteCityCommand) ? [typeof(Forbidden)] : []));
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        Assert.Equal(
            [typeof(ValidationFailed), typeof(Forbidden)],
            catalog.ErrorsOf(catalog.Find(typeof(DeleteCityCommand))!));
        Assert.Equal(
            [typeof(ValidationFailed)],
            catalog.ErrorsOf(catalog.Find(typeof(CreateCityCommand))!));
    }

    [Fact]
    public void ErrorsOf_WithFilterRegisteredBeforeUseCases_StillAddsItsErrors()
    {
        ServiceCollection services = new();
        services.AddSingleton<CallLog>();
        services.AddUseCaseFilter<ForbiddingFilter>(_ => [typeof(Forbidden)]);
        services.AddUseCases([typeof(Services).Assembly]);
        using ServiceProvider provider = services.BuildServiceProvider();
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        Assert.Equal([typeof(Forbidden)], catalog.ErrorsOf(catalog.Find(typeof(PingQuery))!));
    }

    [Fact]
    public void ErrorsOf_WithTwoFiltersDeclaringSameError_ListsItOnce()
    {
        using ServiceProvider provider = Services.Build(services => services
            .AddUseCaseFilter<ForbiddingFilter>(_ => [typeof(Forbidden)])
            .AddUseCaseFilter<FirstFilter>(_ => [typeof(Forbidden)]));
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        Assert.Equal([typeof(Forbidden)], catalog.ErrorsOf(catalog.Find(typeof(PingQuery))!));
    }

    [Fact]
    public void ErrorsOf_WithFilterDeclaringNonAmbientError_Throws()
    {
        using ServiceProvider provider = Services.Build(services =>
            services.AddUseCaseFilter<UndeclaredErrorFilter>(_ => [typeof(UndeclaredError)]));
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();
        UseCaseDescriptor useCase = catalog.Find(typeof(PingQuery))!;

        InvalidOperationException exception =
            Assert.Throws<InvalidOperationException>(() => catalog.ErrorsOf(useCase));

        Assert.Contains(nameof(UndeclaredErrorFilter), exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(UndeclaredError), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddUseCaseFilter_WithErrors_RegistersTheFilter()
    {
        using ServiceProvider provider = Services.Build(services =>
            services.AddUseCaseFilter<ForbiddingFilter>(_ => [typeof(Forbidden)]));
        using IServiceScope scope = provider.CreateScope();

        Assert.IsType<ForbiddingFilter>(Assert.Single(scope.ServiceProvider.GetServices<IUseCaseFilter>()));
    }

    [Fact]
    public void ErrorsOf_WithConcurrencyConflictFilter_AddsConflictToEveryUseCase()
    {
        using ServiceProvider provider = Services.Build(services => services.AddConcurrencyConflictFilter());
        IUseCaseCatalog catalog = provider.GetRequiredService<IUseCaseCatalog>();

        Assert.All(
            catalog.UseCases,
            useCase => Assert.Contains(typeof(ConcurrencyConflict), catalog.ErrorsOf(useCase)));
    }

    [Fact]
    public void AddConcurrencyConflictFilter_CalledTwice_RegistersOneFilter()
    {
        using ServiceProvider provider = Services.Build(services => services
            .AddConcurrencyConflictFilter(static exception => exception is System.Data.DBConcurrencyException)
            .AddConcurrencyConflictFilter());
        using IServiceScope scope = provider.CreateScope();

        Assert.Single(scope.ServiceProvider.GetServices<IUseCaseFilter>());
    }

    [Fact]
    public async Task HandleAsync_WithConflictDetectedByPredicate_ReturnsConcurrencyConflictAsync()
    {
        using ServiceProvider provider = Services.Build(services => services
            .AddConcurrencyConflictFilter(static exception => exception is System.Data.DBConcurrencyException)
            .AddUseCaseFilter<LosingRaceFilter>());
        using IServiceScope scope = provider.CreateScope();

        Result<CityDto, RenameCityError> result = await scope.ServiceProvider
            .GetRequiredService<IRenameCityCommandHandler>()
            .HandleAsync(new RenameCityCommand(1, "Odesa"), Token);

        Assert.IsType<ConcurrencyConflict>(result.Error);
    }

    [Fact]
    public async Task HandleAsync_WithConflictDetectedByRegisteredDetector_ReturnsConcurrencyConflictAsync()
    {
        using ServiceProvider provider = Services.Build(services => services
            .AddSingleton<IConcurrencyConflictDetector, LostRaceDetector>()
            .AddConcurrencyConflictFilter()
            .AddUseCaseFilter<LosingRaceFilter>());
        using IServiceScope scope = provider.CreateScope();

        Result<string?> result = await scope.ServiceProvider
            .GetRequiredService<IUseCaseHandler<PingQuery, string?>>()
            .HandleAsync(new PingQuery(null), Token);

        Assert.IsType<ConcurrencyConflict>(result.Error);
    }

    [Fact]
    public async Task HandleAsync_WithExceptionNoDetectorRecognizes_LetsItThroughAsync()
    {
        using ServiceProvider provider = Services.Build(services => services
            .AddConcurrencyConflictFilter(static exception => exception is System.Data.DBConcurrencyException)
            .AddUseCaseFilter<BrokenFilter>());
        using IServiceScope scope = provider.CreateScope();
        IUseCaseHandler<PingQuery, string?> handler =
            scope.ServiceProvider.GetRequiredService<IUseCaseHandler<PingQuery, string?>>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(new PingQuery(null), Token));
    }
}
