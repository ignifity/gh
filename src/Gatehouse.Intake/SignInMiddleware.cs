using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The sign in at the doors, in front of every Function that a call starts (DoorSignIn has the
/// rules; this class is the wiring). It stands in one place, so a door that is added later
/// cannot forget it.
///
/// Dark until the platform says that its authentication is on: then nothing is read, nothing
/// is kept and the Function runs as it always did. When the platform says on, a door is
/// refused with 401 when no identity of Microsoft Entra ID signed in, and who signed in is
/// kept for the Function, which puts it on its event. The door of the service hook is outside.
/// </summary>
public sealed class SignInMiddleware(ILogger<SignInMiddleware> logger) : IFunctionsWorkerMiddleware
{
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        if (!DoorSignIn.IsOn(Environment.GetEnvironmentVariable(DoorSignIn.PlatformSaysOn)))
        {
            await next(context);
            return;
        }

        var request = await context.GetHttpRequestDataAsync();
        if (request is null)
        {
            await next(context);
            return;
        }

        var door = context.FunctionDefinition.Name;
        var header = request.Headers.TryGetValues(DoorSignIn.PrincipalHeader, out var values) ? values.FirstOrDefault() : null;
        var decision = DoorSignIn.Decide(true, door, header);
        if (decision.Refused)
        {
            // The reason holds no value of a claim (DoorSignIn.Read).
            logger.LogWarning("Door {Door} refused a call: {Why}.", door, DoorSignIn.Read(header).Why);
            var response = request.CreateResponse(HttpStatusCode.Unauthorized);
            await response.WriteStringAsync(DoorSignIn.Refusal);
            context.GetInvocationResult().Value = response;
            return;
        }

        if (decision.SignedIn is not null)
        {
            context.Items[DoorSignIn.Item] = decision.SignedIn;
            logger.LogInformation("Door {Door}: signed in as {SignedIn}.", door, decision.SignedIn);
        }

        await next(context);
    }
}
