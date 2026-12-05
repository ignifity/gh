using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The door for a deletion of the run records of one system, HTTP trigger with Function key
/// auth: the deletion workflow calls it on a merged request (ops/deletion.json), or an
/// operator, and nothing else does. It publishes one event and answers with the id of the
/// record. The hub names the records or deletes them: the door reads no record and holds no
/// role that could delete one (docs/data-control-design.md, section 7). The rules are in
/// DeletionAsks; this class is the wiring.
/// </summary>
public sealed class RequestDeletionFunction(IEventPublisher publisher, ILogger<RequestDeletionFunction> logger)
{
    [Function("RequestDeletion")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "deletions")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string body;
        using (var reader = new StreamReader(request.Body))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        var answer = await DeletionAsks.HandleAsync(body, publisher, cancellationToken, DoorSignIn.Of(request.FunctionContext.Items));
        if (answer.RunId is null)
        {
            logger.LogWarning("Deletion request refused: {Reason}", answer.Body);
        }
        else
        {
            logger.LogInformation("Deletion request {RunId} asked for ({Bytes} bytes in).", answer.RunId, body.Length);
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
