using FastEndpoints;
using FastEndpoints.Swagger;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Endpoints.PxWeb;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;
using PxWebAiSearch.Api.Infrastructure.Models;
using PxWebAiSearch.Api.Infrastructure.PxWebApi;
using Refit;

var builder = WebApplication.CreateBuilder(args);

// --- Settings ---
var models = ModelSettings.FromConfiguration(builder.Configuration);
if (string.IsNullOrWhiteSpace(models.BaseUrl))
    throw new InvalidOperationException("MODELS_BASE_URL is not set (the models' OpenAI-compatible API, without /v1).");

var kb = KnowledgeBaseSettings.FromConfiguration(builder.Configuration);
if (string.IsNullOrWhiteSpace(kb.Url))
    throw new InvalidOperationException("KB_URL is not set (the knowledge base, without a path: its public API is under /public).");

var pxWebApi = PxWebApiSettings.FromConfiguration(builder.Configuration);
if (string.IsNullOrWhiteSpace(pxWebApi.Url))
    throw new InvalidOperationException("PXWEBAPI_URL is not set (PxWebApi with its path, e.g. http://pxweb-api:8080/api/v2).");

var indexing = IndexingSettings.FromConfiguration(builder.Configuration);
var search = builder.Configuration.GetSection("Search").Get<SearchSettings>() ?? new SearchSettings();
var intentAgent = SearchIntentAgentDefinition.FromConfiguration(builder.Configuration, builder.Environment.ContentRootPath);

builder.Services.AddSingleton(models);
builder.Services.AddSingleton(kb);
builder.Services.AddSingleton(pxWebApi);
builder.Services.AddSingleton(indexing);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(search);
builder.Services.AddSingleton(intentAgent);

// --- Agents ---
builder.Services.AddSingleton(new SearchIntentAgent(
    ModelClients.CreateChatClient(models.BaseUrl, models.ApiKey, intentAgent.Model, models.NetworkTimeout),
    intentAgent));

// --- Knowledge base ---
// Its public API, with the enclave's key. No key yet is not fatal: the key is made in the knowledge base
// app once the stack is up, and until then every call is a 401 (PxWeb falls back to keyword search).
builder.Services.AddRefitClient<IKnowledgeBaseApi>()
    .ConfigureHttpClient(c =>
    {
        c.BaseAddress = new Uri(kb.Url.TrimEnd('/'));
        c.DefaultRequestHeaders.Add("X-Api-Key", kb.ApiKey);
    });

builder.Services.AddScoped<SearchService>();

// --- Indexing ---
// Everything is read through PxWebApi, never from its database. Singletons, as the service that runs them is.
builder.Services.AddHttpClient<PxWebApiClient>(c => c.Timeout = TimeSpan.FromMinutes(5));
builder.Services.AddSingleton<LiveCatalogues>();
builder.Services.AddSingleton<TableExtras>();
builder.Services.AddSingleton<CatalogueReader>();
builder.Services.AddSingleton<CataloguePublisher>();
builder.Services.AddSingleton<CatalogueIndexer>();
builder.Services.AddSingleton<IndexingService>();
builder.Services.AddHostedService(s => s.GetRequiredService<IndexingService>());

// --- HTTP ---
// Called server to server only (PxWebApi forwards its ai-search plugin's requests here), never from a browser: no CORS.
builder.Services.AddFastEndpoints();
builder.Services.SwaggerDocument(o =>
{
    o.DocumentSettings = s =>
    {
        s.Title = "PxWeb AI Search";
        s.Version = "v1";
    };
});

var app = builder.Build();

if (string.IsNullOrWhiteSpace(kb.ApiKey))
    app.Logger.LogWarning("KB_API_KEY is not set: the knowledge base will refuse every search. Create a key in the knowledge base app.");
if (kb.FolderId is null)
    app.Logger.LogWarning("KB_FOLDER_ID is not set: nothing can be indexed, so there is nothing to search.");
if (string.IsNullOrWhiteSpace(indexing.ReindexKey))
    app.Logger.LogWarning("REINDEX_KEY is not set: POST /api/reindex refuses every call.");
if (string.IsNullOrWhiteSpace(pxWebApi.AdminKey))
    app.Logger.LogWarning("PXWEBAPI_ADMIN_KEY is not set: POST /api/reindex can't rebuild PxWebApi's search index.");

// Also what is running, for the test harness to record with its results. Nothing secret.
var about = new
{
    Status = "ok",
    Version = app.Configuration["APP_VERSION"] ?? "dev",
    Prompt = intentAgent.PromptHash,
    Model = app.Configuration["MODEL_LABEL"] is { Length: > 0 } label ? label : intentAgent.Model,
    intentAgent.Temperature,
    Search = search,
};
// Search and health through PxWeb's address, for the search eval harness: off unless SEARCH_TEST_ROUTES is true.
app.UseMiddleware<TestRoutes>(app.Configuration.GetValue("SEARCH_TEST_ROUTES", false));
app.MapGet("/health", () => about);
app.UseFastEndpoints(c => c.Endpoints.RoutePrefix = "api");
app.UseSwaggerGen();

app.Run();
