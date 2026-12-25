using System.Text.Json.Serialization;
using AutoCtor;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateSlimBuilder(args);

// Replace the service provider with our own
builder.Host.UseServiceProviderFactory(new ServiceProviderFactory());

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
});

var app = builder.Build();

var todosApi = app.MapGroup("/todos");
todosApi.MapGet("/", (TodoHandler handler) => handler.Handle())
    .WithName("GetTodos");

todosApi.MapGet("/{id}", Results<Ok<Todo>, NotFound> (int id, TodoHandler handler) =>
    handler.Handle().FirstOrDefault(a => a.Id == id) is { } todo
        ? TypedResults.Ok(todo)
        : TypedResults.NotFound())
    .WithName("GetTodoById");

app.Run();

// ----------------------------------------------------------------------------

[JsonSerializable(typeof(Todo[]))]
internal partial class AppJsonSerializerContext : JsonSerializerContext;

// ----------------------------------------------------------------------------

[ServiceProvider(Fallback = nameof(_fallback))]
[ScanScoped(service: typeof(IHandler<>), As = ScanAs.Self)]
internal sealed partial class ExampleServiceProvider
{
    private readonly IServiceProvider _fallback;

    // The host only disposes this provider, so track the fallback to have it disposed too.
    public ExampleServiceProvider(IServiceProvider fallback) => _fallback = Track(fallback);
}

internal class ServiceProviderFactory : IServiceProviderFactory<IServiceCollection>
{
    public IServiceCollection CreateBuilder(IServiceCollection services) => services;

    public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder)
    {
        ExampleServiceProvider provider = null!;
        containerBuilder.AddSingleton<IHttpContextFactory>(_ => new DefaultHttpContextFactory(provider));
        return provider = new ExampleServiceProvider(containerBuilder.BuildServiceProvider(true));
    }
}

internal record Todo(int Id, string? Title, DateOnly? DueBy = null, bool IsComplete = false);

[AutoConstruct]
internal partial class TodoHandler : IHandler<Todo[]>
{
    public Todo[] Handle()
    {
        return new Todo[] {
            new(1, "Walk the dog"),
            new(2, "Do the dishes", DateOnly.FromDateTime(DateTime.Now)),
            new(3, "Do the laundry", DateOnly.FromDateTime(DateTime.Now.AddDays(1))),
            new(4, "Clean the bathroom"),
            new(5, "Clean the car", DateOnly.FromDateTime(DateTime.Now.AddDays(2)))
        };
    }
}

internal interface IHandler<TResponse>
{
    TResponse Handle();
}
