using Azure.Identity;
using Azure.Messaging.EventGrid;
using Gatehouse.Intake;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

// Required settings first. A missing one stops here with a message that names the fix.
var settings = IntakeSettings.Read(builder.Configuration);

var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
{
    ManagedIdentityClientId = settings.ManagedIdentityClientId,
});

// Trigger rules come from App Configuration and nowhere else. Loaded once at startup;
// a rule change restarts the app (to check: the refresh middleware once rules change often).
builder.Configuration.AddAzureAppConfiguration(options =>
    options.Connect(new Uri(settings.AppConfigEndpoint), credential)
        .Select("Gatehouse:*"));

var rules = TriggerRuleSet.Parse(builder.Configuration[TriggerRuleSet.ConfigurationKey]);

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(rules);
// The indexer function builds its clients per call; it only needs the credential here.
builder.Services.AddSingleton<Azure.Core.TokenCredential>(credential);
builder.Services.AddSingleton(new EventGridPublisherClient(new Uri(settings.EventGridTopicEndpoint), credential));
builder.Services.AddSingleton(_ => new CosmosClient(settings.CosmosEndpoint, credential));
builder.Services.AddSingleton<IDeliveryStore>(provider =>
    new CosmosDeliveryStore(provider.GetRequiredService<CosmosClient>()
        .GetContainer(IntakeSettings.CosmosDatabase, IntakeSettings.DeliveriesContainer)));
// The results door keeps a file for the hub in the same container, under an id of its own.
builder.Services.AddSingleton<IResultsInbox>(provider =>
    new CosmosResultsInbox(provider.GetRequiredService<CosmosClient>()
        .GetContainer(IntakeSettings.CosmosDatabase, IntakeSettings.DeliveriesContainer)));
builder.Services.AddSingleton<IEventPublisher, EventGridEventPublisher>();
builder.Services.AddSingleton<IntakeProcessor>();

// The sign in at the doors stands in front of every Function that a call starts, and of no
// other: the timer of the daily check is started by the host (DoorSignIn, SignInMiddleware).
// The test for a call is the one of Microsoft Learn's guide for the isolated worker model.
builder.UseWhen<SignInMiddleware>(context =>
    context.FunctionDefinition.InputBindings.Values
        .First(binding => binding.Type.EndsWith("Trigger")).Type == "httpTrigger");

builder.Build().Run();
