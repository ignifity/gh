using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The door for an evaluation run, HTTP trigger with Function key auth: the ops workflow calls
/// it on a merged request (ops/evaluation.json), or an operator, and nothing else does. It
/// publishes one event and answers with the run id. The hub does the run, on the prompt
/// version and the snapshot the request names, and never touches the card
/// (docs/spoke-design.md, decision 15). The rules are in EvaluationAsks; this class is the wiring.
/// </summary>
public sealed class RequestEvaluationFunction(IEventPublisher publisher, ILogger<RequestEvaluationFunction> logger)
{
    [Function("RequestEvaluation")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "evaluations")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string body;
        using (var reader = new StreamReader(request.Body))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }

        var answer = await EvaluationAsks.HandleAsync(body, publisher, cancellationToken, DoorSignIn.Of(request.FunctionContext.Items));
        if (answer.RunId is null)
        {
            logger.LogWarning("Evaluation request refused: {Reason}", answer.Body);
        }
        else
        {
            logger.LogInformation("Evaluation run {RunId} asked for ({Bytes} bytes in).", answer.RunId, body.Length);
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
