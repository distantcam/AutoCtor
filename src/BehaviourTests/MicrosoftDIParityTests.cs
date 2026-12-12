using AutoCtor;
using Microsoft.Extensions.DependencyInjection;

// Runs the same probes against an AutoCtor container and the equivalent Microsoft DI container,
// and expects identical answers. Each probe is one line of a report, so a failure shows every
// difference at once.
internal sealed class MicrosoftDIParityTests
{
    private static readonly Type[] s_probes =
    [
        typeof(ISingleton), typeof(IScoped), typeof(ITransient), typeof(IUnregistered),
        typeof(IEnumerable<ISingleton>), typeof(IEnumerable<IScoped>), typeof(IEnumerable<ITransient>),
        typeof(IEnumerable<IUnregistered>),
        typeof(IServiceProvider), typeof(IServiceScopeFactory), typeof(IServiceProviderIsService),
        typeof(IKeyedServiceProvider), typeof(IServiceProviderIsKeyedService),
    ];

    private static readonly (Type Type, string Key)[] s_keyedProbes =
    [
        (typeof(ISingleton), "k"), (typeof(IScoped), "k"), (typeof(ITransient), "k"),
        (typeof(ISingleton), "missing"), (typeof(IEnumerable<IUnregistered>), "k"),
    ];

    // AutoCtor matches MS DI with scope validation on (as ASP.NET Core runs it in Development):
    // resolving a scoped service from the root throws.
    [Test]
    public async Task MatchesMicrosoft()
    {
        var microsoft = new ServiceCollection()
            .AddSingleton<ISingleton, Singleton>()
            .AddScoped<IScoped, Scoped>()
            .AddTransient<ITransient, Transient>()
            .AddKeyedSingleton<ISingleton, Singleton>("k")
            .AddKeyedScoped<IScoped, Scoped>("k")
            .AddKeyedTransient<ITransient, Transient>("k")
            .BuildServiceProvider(validateScopes: true);

        var expected = Report(microsoft);
        var actual = Report(new ParityContainer());
        await Assert.That(actual).IsEqualTo(expected);
    }

    private static string Report(IServiceProvider root)
    {
        var lines = new List<string>();
        var rootIsService = root.GetRequiredService<IServiceProviderIsService>();
        var rootIsKeyed = root.GetRequiredService<IServiceProviderIsKeyedService>();

        using var scope1 = root.CreateScope();
        using var scope2 = root.CreateScope();
        var scoped = scope1.ServiceProvider;
        var scopeIsService = scoped.GetRequiredService<IServiceProviderIsService>();

        foreach (var type in s_probes)
        {
            var name = Name(type);
            lines.Add($"root  IsService {name}: {rootIsService.IsService(type)}");
            lines.Add($"scope IsService {name}: {scopeIsService.IsService(type)}");
            lines.Add($"root  Get {name}: {Describe(() => root.GetService(type))}");
            lines.Add($"scope Get {name}: {Describe(() => scoped.GetService(type))}");
            Func<object?> inScope1 = () => scoped.GetService(type);
            lines.Add($"scope Get twice {name}: {Same(inScope1, inScope1)}");
            lines.Add($"two scopes {name}: {Same(inScope1, () => scope2.ServiceProvider.GetService(type))}");
        }

        var rootKeyed = (IKeyedServiceProvider)root;
        var scopedKeyed = (IKeyedServiceProvider)scoped;
        foreach (var (type, key) in s_keyedProbes)
        {
            var name = $"{Name(type)}[{key}]";
            lines.Add($"root  IsKeyed {name}: {rootIsKeyed.IsKeyedService(type, key)}");
            Func<object?> inScope = () => scopedKeyed.GetKeyedService(type, key);
            lines.Add($"root  GetKeyed {name}: {Describe(() => rootKeyed.GetKeyedService(type, key))}");
            lines.Add($"scope GetKeyed {name}: {Describe(inScope)}");
            lines.Add($"scope GetKeyed twice {name}: {Same(inScope, inScope)}");
        }

        // Disposal: a scope disposes what it created, the root disposes singletons.
        var probeScope = root.CreateScope();
        var s = probeScope.ServiceProvider.GetRequiredService<ISingleton>();
        var sc = probeScope.ServiceProvider.GetRequiredService<IScoped>();
        var t = probeScope.ServiceProvider.GetRequiredService<ITransient>();
        probeScope.Dispose();
        lines.Add($"scope disposed: singleton={s.Disposed} scoped={sc.Disposed} transient={t.Disposed}");
        lines.Add($"scope use after dispose: {Describe(() => probeScope.ServiceProvider.GetService(typeof(IScoped)))}");
        ((IDisposable)root).Dispose();
        lines.Add($"root disposed: singleton={s.Disposed}");
        lines.Add($"root use after dispose: {Describe(() => root.GetService(typeof(ISingleton)))}");
        var keyedAfterDispose = Describe(() => rootKeyed.GetKeyedService(typeof(ISingleton), "k"));
        lines.Add($"root keyed use after dispose: {keyedAfterDispose}");
        lines.Add($"root CreateScope after dispose: {Describe(root.CreateScope)}");

        return string.Join(Environment.NewLine, lines);
    }

    private static string Name(Type type) => type.IsGenericType
        ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}"
            + $"<{string.Join(",", type.GetGenericArguments().Select(Name))}>"
        : type.Name;

    private static string Describe(Func<object?> get)
    {
        try
        {
            return get() switch
            {
                null => "null",
                System.Collections.IEnumerable e => $"{e.Cast<object>().Count()} items",
                _ => "instance",
            };
        }
        catch (Exception ex)
        {
            return $"throws {ex.GetType().Name}";
        }
    }

    private static string Same(Func<object?> a, Func<object?> b)
    {
        try
        {
            var (x, y) = (a(), b());
            if (x is null || y is null) return "n/a";
            if (x is System.Collections.IEnumerable ex && y is System.Collections.IEnumerable ey)
                return ex.Cast<object>().SequenceEqual(ey.Cast<object>(), ReferenceEqualityComparer.Instance)
                    ? "same items" : "different items";
            return ReferenceEquals(x, y) ? "same" : "different";
        }
        catch (Exception ex)
        {
            return $"throws {ex.GetType().Name}";
        }
    }
}

internal interface ITracked { bool Disposed { get; } }
internal interface ISingleton : ITracked;
internal interface IScoped : ITracked;
internal interface ITransient : ITracked;
internal interface IUnregistered;

internal abstract class Tracked : ITracked, IDisposable
{
    public bool Disposed { get; private set; }
    public void Dispose() => Disposed = true;
}

internal sealed class Singleton : Tracked, ISingleton;
internal sealed class Scoped : Tracked, IScoped;
internal sealed class Transient : Tracked, ITransient;

[ServiceProvider]
[Singleton<ISingleton, Singleton>]
[Scoped<IScoped, Scoped>]
[Transient<ITransient, Transient>]
[Singleton<ISingleton, Singleton>(Key = "k")]
[Scoped<IScoped, Scoped>(Key = "k")]
[Transient<ITransient, Transient>(Key = "k")]
internal sealed partial class ParityContainer;
