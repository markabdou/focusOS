using FocusOS;

var key = Guid.NewGuid().ToString("N");
var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusOS", "Debug");
using var store = new ModeStore(data);
await using var app = Api.Create(store, key, new PreviewLauncher());
await app.StartAsync();
Console.WriteLine($"FocusOS debug server: {app.Urls.Single()}");
Console.WriteLine($"Use X-Focus-Key: {key} for this session only. Launches are simulated.");
await app.WaitForShutdownAsync();
