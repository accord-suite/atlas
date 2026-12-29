using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Accord.Web;
using Accord.Web.Core.Services;
using Microsoft.FluentUI.AspNetCore.Components;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<DemoApiService>();
builder.Services.AddScoped<InventoryApiService>();
builder.Services.AddScoped<InventoryUpdateApiService>();
builder.Services.AddScoped<PublicStatusApiService>();
builder.Services.AddFluentUIComponents();

await builder.Build().RunAsync();
