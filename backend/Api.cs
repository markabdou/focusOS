using System.Net;

namespace FocusOS;

public static class Api
{
    public static WebApplication Create(ModeStore store, string key, ILauncher launcher, string? assets = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = assets
        });
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, 0);
            k.Limits.MaxRequestBodySize = 32768;
        });
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            var r = ctx.Request;
            var host = $"127.0.0.1:{ctx.Connection.LocalPort}";
            if (r.Host.Value != host || (r.Headers.Origin.Count > 0 && r.Headers.Origin.ToString() != "http://" + host)
                || (r.Path.StartsWithSegments("/api") && r.Headers["X-Focus-Key"].ToString() != key))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            await next();
        });
        if (assets != null) { app.UseDefaultFiles(); app.UseStaticFiles(); }
        var api = app.MapGroup("/api");
        api.MapGet("/apps", () => Task.Run(Installed.Scan));
        api.MapGet("/tasks", () => store.Tasks());
        api.MapPost("/tasks", (Change change) =>
        {
            try { return Results.Ok(store.Apply(change)); }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        });
        api.MapGet("/modes", () => store.List());
        api.MapPost("/modes", (Draft draft) => Save(store, draft, null));
        api.MapPut("/modes/{id:guid}", (Guid id, Draft draft) => Save(store, draft, id));
        api.MapDelete("/modes/{id:guid}", (Guid id) => { if (!store.Delete(id)) return Results.NotFound(); store.Notify(); return Results.NoContent(); });

        var gate = new SemaphoreSlim(1);
        api.MapPost("/modes/{id:guid}/activate", async (Guid id) =>
        {
            if (!await gate.WaitAsync(0)) return Results.Conflict(new { error = "A mode is starting." });
            try
            {
                var mode = store.Get(id);
                if (mode == null) return Results.NotFound();
                var outcomes = new List<Outcome>();
                foreach (var action in mode.Actions)
                    outcomes.Add(await Task.Run(() => launcher.Run(action)));
                return Results.Ok(outcomes);
            }
            finally { gate.Release(); }
        });
        return app;
    }

    static IResult Save(ModeStore store, Draft draft, Guid? id)
    {
        try
        {
            var mode = store.Save(draft.Validate(), id);
            if (mode == null) return Results.NotFound();
            store.Notify(); return id == null ? Results.Created($"/api/modes/{mode.Id}", mode) : Results.Ok(mode);
        }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}
