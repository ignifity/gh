using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The door for a check of the register against a snapshot of the standards, HTTP trigger with
/// Function key auth: the reassessment workflow calls it on a merged request
/// (ops/reassessment.json), or an operator, and nothing else does. It publishes one event and
/// answers with the id of the record. The hub does the check: it asks the board which systems
/// there are, and in the mode preview it writes nothing on a card (docs/spoke-design.md,
/// decision 22). The rules are in ReassessmentAsks; this class is the wiring.
/// </summary>
public sealed class RequestReassessmentFunction(IEventPublisher publisher, ILogger<RequestReassessmentFunction> logger)
{
    [Function("RequestReassessment")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "reassessments")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string body;
        using (var reader = new StreamReader(request.Body))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        var answer = await ReassessmentAsks.HandleAsync(body, publisher, cancellationToken, DoorSignIn.Of(request.FunctionContext.Items));
        if (answer.RunId is null)
        {
            logger.LogWarning("Check of the register refused: {Reason}", answer.Body);
        }
        else
        {
            logger.LogInformation("Check of the register {RunId} asked for ({Bytes} bytes in).", answer.RunId, body.Length);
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
