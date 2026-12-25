using AutoCtor;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

// A scope of the container has to open a matching scope on its fallback. validateScopes makes
// Microsoft DI throw if a scoped service is asked for from its root instead.
internal sealed class FallbackTests
{
    private static ServiceProvider BuildHost() => new ServiceCollection()
        .AddScoped<IScoped, Scoped>()
        .BuildServiceProvider(validateScopes: true);

    [Test]
    public async Task ScopedServiceComesFromAFallbackScope()
    {
        using var host = BuildHost();
        using var container = new FallbackContainer(host);

        using var scope1 = container.CreateScope();
        using var scope2 = container.CreateScope();
        var first = scope1.GetRequiredService<IScoped>();

        await Assert.That(scope1.GetRequiredService<IScoped>()).IsSameReferenceAs(first);
        await Assert.That(scope2.GetRequiredService<IScoped>()).IsNotSameReferenceAs(first);

        scope1.Dispose();
        await Assert.That(first.Disposed).IsTrue();
    }

    [Test]
    public async Task FallbackMemberCanBeTheConcreteMicrosoftProvider()
    {
        using var host = BuildHost();
        using var container = new ConcreteFallbackContainer(host);
        using var scope = container.CreateScope();

        await Assert.That(scope.GetRequiredService<IScoped>()).IsNotNull();
    }

    [Test]
    public async Task TrackedFallbackIsDisposedWithTheContainer()
    {
        var host = new ServiceCollection().AddSingleton<ITransient, Transient>().BuildServiceProvider();
        var container = new OwningFallbackContainer(host);
        var service = container.GetRequiredService<ITransient>();

        await container.DisposeAsync();

        await Assert.That(service.Disposed).IsTrue();
    }

    [Test]
    public async Task InjectedCollectionsComeFromTheFallback()
    {
        using var host = new ServiceCollection()
            .AddSingleton<IPlugin, Plugin>()
            .AddSingleton<IPlugin, Plugin>()
            .AddKeyedSingleton<IPlugin, Plugin>("key")
            .BuildServiceProvider(validateScopes: true);
        using var container = new CollectionFallbackContainer(host);
        var consumer = container.GetRequiredService<PluginConsumer>();

        await Assert.That(consumer.Plugins.SequenceEqual(host.GetServices<IPlugin>())).IsTrue();
        await Assert.That(consumer.Keyed.SequenceEqual(host.GetKeyedServices<IPlugin>("key"))).IsTrue();
        await Assert.That(consumer.Unregistered).IsEmpty();
    }

    [Test]
    public async Task CollectionsMergeWithTheFallbackFirst()
    {
        using var host = new ServiceCollection()
            .AddSingleton<IPlugin, Plugin>()
            .AddScoped<IPlugin, Plugin>()
            .AddKeyedSingleton<IPlugin, Plugin>("key")
            .BuildServiceProvider(validateScopes: true);
        using var container = new MergingFallbackContainer(host);
        using var scope = container.CreateScope();
        IServiceProvider provider = scope;

        Type[] keyed = [typeof(Plugin), typeof(OwnPlugin)];
        var services = provider.GetServices<IPlugin>().ToArray();
        await Assert.That(services.Select(s => s.GetType()))
            .IsEquivalentTo([typeof(Plugin), .. keyed], CollectionOrdering.Matching);
        await Assert.That(provider.GetRequiredService<IPlugin>()).IsSameReferenceAs(services[2]);

        await Assert.That(provider.GetKeyedServices<IPlugin>("key").Select(s => s.GetType()))
            .IsEquivalentTo(keyed, CollectionOrdering.Matching);
        await Assert.That(provider.GetKeyedServices<IPlugin>(KeyedService.AnyKey).Select(s => s.GetType()))
            .IsEquivalentTo(keyed, CollectionOrdering.Matching);

        // The scoped consumer sees the same instances, including the fallback's scoped one.
        var consumer = provider.GetRequiredService<PluginConsumer>();
        await Assert.That(consumer.Plugins.SequenceEqual(services)).IsTrue();
        await Assert.That(consumer.Keyed.SequenceEqual(provider.GetKeyedServices<IPlugin>("key"))).IsTrue();
    }
}

internal interface IPlugin;
internal sealed class Plugin : IPlugin;
internal sealed class OwnPlugin : IPlugin;

internal sealed class PluginConsumer(
    IEnumerable<IPlugin> plugins,
    [FromKeyedServices("key")] IEnumerable<IPlugin> keyed,
    IEnumerable<IUnregistered> unregistered)
{
    public IEnumerable<IPlugin> Plugins => plugins;
    public IEnumerable<IPlugin> Keyed => keyed;
    public IEnumerable<IUnregistered> Unregistered => unregistered;
}

[ServiceProvider(Fallback = nameof(_host))]
[Singleton<PluginConsumer, PluginConsumer>]
internal sealed partial class CollectionFallbackContainer(IServiceProvider host)
{
    private readonly IServiceProvider _host = host;
}

[ServiceProvider(Fallback = nameof(_host))]
[Singleton<IPlugin, OwnPlugin>]
[Singleton<IPlugin, OwnPlugin>(Key = "key")]
[Scoped<PluginConsumer, PluginConsumer>]
internal sealed partial class MergingFallbackContainer(IServiceProvider host)
{
    private readonly IServiceProvider _host = host;
}

[ServiceProvider(Fallback = nameof(_host))]
[Singleton<ISingleton, Singleton>]
internal sealed partial class FallbackContainer(IServiceProvider host)
{
    private readonly IServiceProvider _host = host;
}

// ServiceProvider is sealed and has no IServiceScopeFactory, so a direct type check on it doesn't compile.
[ServiceProvider(Fallback = nameof(_host))]
[Singleton<ISingleton, Singleton>]
internal sealed partial class ConcreteFallbackContainer(ServiceProvider host)
{
    private readonly ServiceProvider _host = host;
}

// The pattern WebApiExample uses to own its fallback.
#region ServiceProviderOwnedFallback

[ServiceProvider(Fallback = nameof(_host))]
[Singleton<ISingleton, Singleton>]
internal sealed partial class OwningFallbackContainer
{
    private readonly IServiceProvider _host;

    public OwningFallbackContainer(IServiceProvider host) => _host = Track(host);
}

#endregion
