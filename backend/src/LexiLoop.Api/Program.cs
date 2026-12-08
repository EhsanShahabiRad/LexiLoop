using LexiLoop.Infrastructure;
using LexiLoop.Api.BackgroundServices;
using LexiLoop.Api.Authentication;
using LexiLoop.Infrastructure.Dictionary.Ai;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddDevelopmentDictionaryAi(builder.Environment.EnvironmentName,
    builder.Configuration["urls"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "");
builder.Services.AddFirebaseAuthentication(Environment.GetEnvironmentVariable("FIREBASE_PROJECT_ID")
    ?? builder.Configuration["Firebase:ProjectId"] ?? "");
builder.Services.AddHostedService<DictionaryCoreCoverageWorker>();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();
if (app.Services.GetService<DevelopmentDictionaryAi>() is not null)
{
    app.Logger.LogInformation("Development dictionary AI enabled across restarts; no local monetary ceiling or activation expiry.");
    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-LexiLoop-Quality"] = "unverified";
        await next(context);
    });
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "LexiLoop API v1");
        options.RoutePrefix = "swagger";
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
