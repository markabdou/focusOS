using FocusOS;
using System.Net;
using System.Net.Http.Json;

int checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    Console.WriteLine("PASS " + message); checks++;
}

var dir = Directory.CreateTempSubdirectory("focus-tests-");
try
{
    var found = Installed.Scan();
    Console.WriteLine("Detected apps: " + string.Join(", ", found.Select(a => a.Name)));
    Check(found.All(a => a.Icon.StartsWith("data:image/png;base64,")), "only apps with icons");
    Check(found.DistinctBy(a => a.Name).Count() == found.Count, "unique app names");
    foreach (var app in found.Where(a => a.Kind == "package"))
        new Draft("Test", "lime", [new("package", app.Target)]).Validate();
    var fake = new Step("package", "ChatGPT|Fake_Family!App /invalid");
    Check(new WindowsLauncher().Run(fake).Status == "App missing", "reject forged package at launch");
    try { new Draft("Test", "lime", [fake]).Validate(); throw new Exception("Unregistered package"); }
    catch (ArgumentException) { Check(true, "reject forged package on save"); }
    var key = Guid.NewGuid().ToString("N");
    var actions = new Step[] { new("app", Environment.ProcessPath!), new("web", "https://example.org") };
    var draft = new Draft("Mark's study mode", "lime", actions);
    Guid id;
    using (var store = new ModeStore(dir.FullName))
    {
        await using var api = Api.Create(store, key, new PreviewLauncher());
        await api.StartAsync();
        using var client = new HttpClient { BaseAddress = new(api.Urls.Single() + "/api/") };
        Check((await client.GetAsync("modes")).StatusCode == HttpStatusCode.Forbidden, "anonymous requests rejected");
        client.DefaultRequestHeaders.Add("X-Focus-Key", key);
        client.DefaultRequestHeaders.Add("Origin", "https://example.org");
        Check((await client.PostAsJsonAsync("modes", draft)).StatusCode == HttpStatusCode.Forbidden, "foreign origin refused");
        client.DefaultRequestHeaders.Remove("Origin");
        Check((await client.GetFromJsonAsync<Mode[]>("modes"))!.Length == 0, "empty library");
        foreach (var bad in new[]{draft with{Name=""},draft with{Actions=[]},draft with{Actions=[actions[0],actions[0]]},
            draft with{Actions=[new("web","file:///test")]},draft with{Actions=[new("app","run.cmd")]},draft with{Actions=[new("shell","test")]}})
            Check((await client.PostAsJsonAsync("modes", bad)).StatusCode == HttpStatusCode.BadRequest, "invalid configuration refused");
        var created = await client.PostAsJsonAsync("modes", draft);
        Check(created.StatusCode == HttpStatusCode.Created, "create mode");
        var saved = (await created.Content.ReadFromJsonAsync<Mode>())!;
        id = saved.Id;
        Check(saved.Name == draft.Name && saved.Actions[1].Target == "https://example.org/", "normalize URL, preserve title");
        var result = await client.PostAsync($"modes/{id}/activate", null);
        var items = (await result.Content.ReadFromJsonAsync<Outcome[]>())!;
        Check(items.Length == 2 && items.All(x => x.Status == "Preview only"), "activate both actions without starting programs");
        Check((await client.PutAsJsonAsync($"modes/{id}", draft with { Name = "School" })).IsSuccessStatusCode, "edit");
        Check((await client.PostAsync($"modes/{Guid.NewGuid()}/activate", null)).StatusCode == HttpStatusCode.NotFound, "unknown mode");
        Check(new WindowsLauncher().Run(actions[0]).Status == "Already running", "skip already running application");
        Check((await client.PostAsJsonAsync("tasks", new Change("add", Text: " "))).StatusCode == HttpStatusCode.BadRequest, "reject empty tasks");
        await client.PostAsJsonAsync("tasks", new Change("add", Text: "Homework"));
        await client.PostAsJsonAsync("tasks", new Change("add", Text: "Read"));
        var tasks = (await client.GetFromJsonAsync<Todo[]>("tasks"))!;
        Check(tasks.Length == 2, "list tasks");
        var second = tasks[1].Id;
        store.Apply(new("up", second));
        Check(store.Tasks()[0].Id == second, "reorder checklist");
        store.Apply(new("rename", second, "Mark's notes ✓"));
        store.Apply(new("check", second, Done: true));
        store.Apply(new("delete", tasks[0].Id));
        Check(store.Tasks().Single().Done, "complete and delete independently");
        Check(store.Placement == new WidgetPlacement(), "widget starts locked at top right");
        store.Placement = new(true, 82, 60);
        store.ShowWidget = false;
        await api.StopAsync();
    }
    using (var store = new ModeStore(dir.FullName))
    {
        Check(store.Placement == new WidgetPlacement(true, 82, 60), "drag and position persist");
        Check(!store.ShowWidget && store.Tasks().Single().Text == "Mark's notes ✓" && store.Tasks()[0].Done, "checklist and preferences survive restart");
        Check(store.Get(id)?.Name == "School", "SQLite data survives restart");
        await using var api = Api.Create(store, key, new PreviewLauncher());
        await api.StartAsync();
        using var client = new HttpClient { BaseAddress = new(api.Urls.Single() + "/api/") };
        client.DefaultRequestHeaders.Add("X-Focus-Key", key);
        Check((await client.DeleteAsync($"modes/{id}")).StatusCode == HttpStatusCode.NoContent && store.List().Count == 0, "delete");
        await api.StopAsync();
    }
    Console.WriteLine($"{checks} checks passed");
}
finally { dir.Delete(true); }
