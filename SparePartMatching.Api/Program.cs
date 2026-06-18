using SparePartMatching.Api.Configuration;
using SparePartMatching.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<MatchingSettings>(
    builder.Configuration.GetSection(MatchingSettings.SectionName));

builder.Services.AddSingleton<TextProcessingService>();
builder.Services.AddSingleton<ScoringService>();
builder.Services.AddSingleton<MatchingService>();
builder.Services.AddSingleton<ExcelDataService>();
builder.Services.AddSingleton<EmbeddingService>();
builder.Services.AddSingleton<EmbeddingIndexService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Spare Part Matching API",
        Version = "v1",
        Description = "Exact + comprehensive spare part matching (≥75% confidence threshold)"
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

app.Run();
