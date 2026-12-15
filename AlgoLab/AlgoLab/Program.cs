using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using AlgoLab;
using AlgoLab.Services;
using ApexCharts;


var builder =
    WebAssemblyHostBuilder
        .CreateDefault(args);


builder.RootComponents
    .Add<App>("#app");


builder.RootComponents
    .Add<HeadOutlet>(
        "head::after");


// =============================================
// BACKEND API
// =============================================

var apiAddress = builder.Configuration["Api:BaseUrl"];
var host = new Uri(builder.HostEnvironment.BaseAddress);
var apiBase = string.IsNullOrWhiteSpace(apiAddress)
    ? new Uri(host.GetLeftPart(UriPartial.Authority) + "/")
    : new Uri(apiAddress.Trim().TrimEnd('/') + "/", UriKind.Absolute);

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = apiBase });


// =============================================
// SERVICES
// =============================================

builder.Services
    .AddScoped<ExperimentHistoryService>();

builder.Services
    .AddScoped<ExperimentSaveService>();


// =============================================
// CHARTS
// =============================================

builder.Services.AddApexCharts();


await builder
    .Build()
    .RunAsync();