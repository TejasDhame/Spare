using Microsoft.Extensions.Options;
using SparePartMatching.Api.Services;
using SparePartMatching.Application;
using SparePartMatching.Core.Configuration;
using SparePartMatching.Core.Interfaces;
using SparePartMatching.Core.Models;
using SparePartMatching.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<MatchingSettings>(
    builder.Configuration.GetSection(MatchingSettings.SectionName));

builder.Services.AddApplication();
builder.Services.AddInfrastructure();
builder.Services.AddSingleton<MatchingJobState>();
builder.Services.AddScoped<IExactSpareJsonMatchingService, ExactSpareJsonMatchingService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Spare Part Matching API",
        Version = "v1",
        Description = "Exact + comprehensive spare part matching with Lilly Excel format support"
    });
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

var app = builder.Build();

app.UseCors();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger"));

var settings = app.Services.GetRequiredService<IOptions<MatchingSettings>>().Value;
var logger = app.Services.GetRequiredService<ILogger<Program>>();
var embeddingService = app.Services.GetRequiredService<IEmbeddingService>();
var embeddingIndexService = app.Services.GetRequiredService<IEmbeddingIndexService>();
var jobState = app.Services.GetRequiredService<MatchingJobState>();

jobState.SetIdle(new MatchingJobStatus(
    "Idle",
    embeddingService.ModelAvailable,
    embeddingIndexService.InventoryEmbeddingsExist(),
    embeddingIndexService.ModelEmbeddingsExist(),
    null, null, null, null,
    $"Ready. Excel: {settings.ExcelFilePath}"));

logger.LogInformation(
    "Spare Part Matching API started. Inventory sheet: {Inventory}, Vendor sheet: {Vendor}",
    settings.InventorySheetName,
    settings.VendorPartsSheetName);

app.Run();
