using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;

namespace PxWebAiSearch.Api.Infrastructure.Models;

/// <summary>Chat clients against the model router (LiteLLM, OpenAI-compatible).</summary>
public static class ModelClients
{
    /// <summary>
    /// A chat client for <paramref name="model"/> (a LiteLLM model name) with no retries: a retried
    /// call is a second generation on the GPU while the first may still be running.
    /// </summary>
    public static IChatClient CreateChatClient(string baseUrl, string apiKey, string model, TimeSpan networkTimeout)
    {
        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(baseUrl.TrimEnd('/') + "/v1"),
            NetworkTimeout = networkTimeout,
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
        };
        return new OpenAIClient(new ApiKeyCredential(apiKey), options).GetChatClient(model).AsIChatClient();
    }
}
