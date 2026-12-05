using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The door Azure DevOps service hooks knock on. The route is anonymous because the
/// shared header is the check; a Function key would be a second secret for the same job.
/// Answers are content free: outcome and ids, never work item text.
/// </summary>
public sealed class ServiceHookFunction(IntakeProcessor processor, IntakeSettings settings, ILogger<ServiceHookFunction> logger)
{
    [Function("ServiceHook")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "servicehook")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (!HeaderMatches(request))
        {
            logger.LogWarning("Service hook refused: the {Header} header is missing or wrong.", IntakeSettings.HeaderName);
            return request.CreateResponse(HttpStatusCode.Unauthorized);
        }

        string body;
        using (var reader = new StreamReader(request.Body))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        var result = await processor.ProcessAsync(body, cancellationToken);
        logger.Log(
            result.Outcome == IntakeOutcome.PublishedAgain ? LogLevel.Warning : LogLevel.Information,
            "Service hook {Outcome}: {Detail} ({Bytes} bytes in)",
            result.Outcome, result.Detail, body.Length);

        // Azure DevOps counts non 2xx answers as failures and disables a subscription that
        // keeps failing, so only an unreadable body gets a 400.
        var response = request.CreateResponse(
            result.Outcome == IntakeOutcome.Refused ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
        await response.WriteStringAsync($"{result.Outcome}: {result.Detail}", cancellationToken);
        return response;
    }

    private bool HeaderMatches(HttpRequestData request)
    {
        if (!request.Headers.TryGetValues(IntakeSettings.HeaderName, out var values))
        {
            return false;
        }

        var presented = values.FirstOrDefault();
        if (string.IsNullOrEmpty(presented))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(presented),
            Encoding.UTF8.GetBytes(settings.ServiceHookHeaderValue));
    }
}
