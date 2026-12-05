using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The door for the measured results of a system, HTTP trigger with Function key auth: the
/// pipeline that measures a system calls it with a results file, and so does the results
/// workflow of this repository on a merged request (ops/results.json). It keeps the file for
/// the hub in the container of deliveries, publishes one event that names it, and answers with
/// the id of the record. The hub attaches the file to the card of the system: the door writes
/// nothing on the board (docs/evidence-and-measures-design.md, section 4.10). The rules are in
/// ResultsAsks; this class is the wiring. It logs the size of what came in and never the file.
/// </summary>
public sealed class ProvideResultsFunction(IResultsInbox inbox, IEventPublisher publisher, ILogger<ProvideResultsFunction> logger)
{
    [Function("ProvideResults")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "results")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string body;
        using (var reader = new StreamReader(request.Body))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        var answer = await ResultsAsks.HandleAsync(body, inbox, publisher, cancellationToken, DoorSignIn.Of(request.FunctionContext.Items));
        if (answer.RunId is null)
        {
            logger.LogWarning("Delivery of results refused: {Reason}", answer.Body);
        }
        else
        {
            logger.LogInformation("Delivery of results {RunId} taken ({Bytes} bytes in).", answer.RunId, body.Length);
        }

        var response = request.CreateResponse((HttpStatusCode)answer.Status);
        if (answer.RunId is not null)
        {
            response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        }

        await response.WriteStringAsync(answer.Body, cancellationToken);
        return response;
    }
}
