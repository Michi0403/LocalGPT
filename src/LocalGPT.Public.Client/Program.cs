using DevExpress.Blazor;
using LocalGPT.PublicSite.Client;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddDevExpressBlazor();
builder.Services.AddScoped<DeviceService>();
await builder.Build().RunAsync();
