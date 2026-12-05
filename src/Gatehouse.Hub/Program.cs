using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Gatehouse.Core;
using Gatehouse.Hub;
using Gatehouse.Hub.Drafting;
using Gatehouse.Standards;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// A second way this program is started, by the hub itself: as the reader of one document of a
// card. It reads the file on its input, answers on its output and ends. It builds no host,
// reads no setting and signs in nowhere (DocumentReading).
if (DocumentReading.IsAskedFor(args))
{
    Environment.Exit(await DocumentReading.AnswerAsync(args, Console.OpenStandardInput(), Console.OpenStandardOutput()));
}

var builder = Host.CreateApplicationBuilder(args);

// Required settings first. A missing one stops here with a message that names the fix.
var settings = HubSettings.Read(builder.Configuration);

var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
{
    ManagedIdentityClientId = settings.ManagedIdentityClientId,
});

// Prompt versions, the judge deployment and the snapshot pin come from App Configuration
// and nowhere else; the run id hashes the prompt version.
builder.Configuration.AddAzureAppConfiguration(options =>
    options.Connect(new Uri(settings.AppConfigEndpoint), credential)
        .Select("Gatehouse:*"));

var hubOptions = HubOptions.Read(builder.Configuration);

// The prompt file is baked into the image; the configured version names it. A missing or
// half readable file, or a heading that disagrees with the configured version, stops here.
var promptPath = Path.Combine(AppContext.BaseDirectory, "prompts", hubOptions.AssessmentPromptVersion + ".md");
if (!File.Exists(promptPath))
{
    throw new InvalidOperationException(
        $"Missing {promptPath}. The prompt version {hubOptions.AssessmentPromptVersion} in App Configuration " +
        "must name a file under prompts/ in the repository, baked into the image.");
}
var assessmentPrompt = AssessmentPrompt.Parse(File.ReadAllText(promptPath));
if (assessmentPrompt.Version != hubOptions.AssessmentPromptVersion)
{
    throw new InvalidOperationException(
        $"The prompt file heading says {assessmentPrompt.Version} but App Configuration says " +
        $"{hubOptions.AssessmentPromptVersion}; the file is the version, fix the one that is wrong.");
}

// Every prompt file in the image, by version, for evaluation runs: a run can name any of
// them, so a version is graded before the configuration points at it. A file that does not
// parse is left out here; the configured version was checked above and stops the start.
var promptCatalog = new Dictionary<string, AssessmentPrompt>(StringComparer.Ordinal);
foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "prompts"), "*.md"))
{
    // A prompt of the intake is no assessment prompt: it has a catalog of its own, below.
    if (RegistrationFiles.IsPromptOfTheIntake(file))
    {
        continue;
    }

    try
    {
        var parsed = AssessmentPrompt.Parse(File.ReadAllText(file));
        promptCatalog[parsed.Version] = parsed;
    }
    catch (Exception unreadable) when (unreadable is InvalidOperationException or ArgumentException)
    {
        Console.Error.WriteLine($"Prompt file {Path.GetFileName(file)} is not readable and is left out of the catalog: {unreadable.Message}");
    }
}

// What the image holds of the intake: its prompts, the schema of a draft registration, the
// checklist and the sources of the test set, for an evaluation run that asks for a draft.
// Reading never stops the start: a file that cannot be read is left out and named here, and a
// run that needs it says why.
var registrationFiles = RegistrationFiles.Load(AppContext.BaseDirectory);
foreach (var problem in registrationFiles.LeftOut)
{
    Console.Error.WriteLine($"The intake, left out: {problem}");
}

Console.WriteLine(
    $"The intake: {registrationFiles.Prompts.Count} prompt(s), {registrationFiles.Sources.Count} source(s) of the test set, " +
    $"the schema of a draft {(registrationFiles.SchemaJson is null ? "missing" : "read")}, " +
    $"the checklist {(registrationFiles.Checklist is null ? "missing" : "read")}. For evaluation runs only.");

// Every register entry in the image, by name, for evaluation runs that name one in place of a
// card (spoke-design decision 24). A file that cannot be read as an entry is left out and named.
var registerEntries = RegisterEntries.Load(Path.Combine(AppContext.BaseDirectory, "register"));
foreach (var problem in registerEntries.Unreadable)
{
    Console.Error.WriteLine($"Register entry left out: {problem}");
}

// The measures of the organization, from the files of measures/ in this image (essential
// outcome 6). A file that is not a measure is left out and named here, and every assessment
// says so on its record and on the card: a rule that could not be read is never silently gone.
var measureCatalog = MeasureCatalog.Load(Path.Combine(AppContext.BaseDirectory, "measures"));
foreach (var problem in measureCatalog.Unreadable)
{
    Console.Error.WriteLine($"Measure left out: {problem}");
}

Console.WriteLine($"Measures of the organization: {measureCatalog.Measures.Count} in catalog {measureCatalog.Id}.");

// The judges the operator named beside the one the hub serves with (essential outcome 3A).
// Where a prompt is processed depends on the deployment, so the organization names a judge
// for each deployment it may use, an evaluation batch grades a judge by its name, and one
// key says which judge serves. A judge that is half named is left out and named here. The
// key that names the serving judge must name a judge that can be used, or the start stops.
var (namedJudges, unreadableJudges) = NamedJudges.Read(builder.Configuration);
foreach (var (name, why) in unreadableJudges)
{
    Console.Error.WriteLine($"Judge {name} left out: {why}");
}

var servingJudge = NamedJudges.Serving(builder.Configuration, namedJudges, unreadableJudges);
if (servingJudge is not null)
{
    // The model of a run record is the deployment that judges.
    hubOptions = hubOptions with { AssessmentModel = servingJudge.Deployment };
}

Console.WriteLine(
    $"Judges: the hub serves with the deployment {hubOptions.AssessmentModel} on " +
    $"{(servingJudge?.Endpoint ?? new Uri(settings.OpenAIEndpoint)).Host}" +
    (servingJudge is null ? "" : $", the judge named {servingJudge.Name}") +
    $". Named for evaluation runs: {(namedJudges.Count == 0 ? "none" : string.Join(", ", namedJudges.Select(judge => judge.Name)))}.");

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(hubOptions);
builder.Services.AddSingleton(assessmentPrompt);
builder.Services.AddSingleton<IReadOnlyDictionary<string, AssessmentPrompt>>(promptCatalog);
builder.Services.AddSingleton(registerEntries);
builder.Services.AddSingleton(registrationFiles);
builder.Services.AddSingleton(measureCatalog);
builder.Services.AddSingleton(new ServiceBusClient(settings.ServiceBusNamespace, credential));
builder.Services.AddSingleton(_ => new CosmosClient(settings.CosmosEndpoint, credential));
builder.Services.AddSingleton<IRunStore>(provider =>
    new CosmosRunStore(provider.GetRequiredService<CosmosClient>()
        .GetContainer(HubSettings.CosmosDatabase, HubSettings.RunsContainer)));
// The results door keeps a file for the hub in the Intake's container. The hub only reads it.
builder.Services.AddSingleton<IStagedResultsReader>(provider =>
    new CosmosStagedResultsReader(
        provider.GetRequiredService<CosmosClient>().GetContainer(HubSettings.CosmosDatabase, HubSettings.DeliveriesContainer),
        provider.GetRequiredService<ILogger<CosmosStagedResultsReader>>()));
builder.Services.AddSingleton<ITraceabilityStore>(provider =>
    new CosmosTraceabilityStore(provider.GetRequiredService<CosmosClient>()
        .GetContainer(HubSettings.CosmosDatabase, HubSettings.TraceabilityContainer)));

// The spoke's hands: the judge, the registration gate, the evidence copies and the
// retrieval store (built per run so the Postgres token is always fresh).
builder.Services.AddSingleton<IJudge>(provider =>
    new AzureOpenAIJudge(
        new AzureOpenAIClient(servingJudge?.Endpoint ?? new Uri(settings.OpenAIEndpoint), credential),
        hubOptions.AssessmentModel,
        provider.GetRequiredService<ILogger<AzureOpenAIJudge>>(),
        servingJudge?.SendsReasoningEffort ?? true));
// The named judges, each with a client of its own account. An evaluation run names one.
builder.Services.AddSingleton(provider => new JudgeSet(
    [.. namedJudges.Select(judge => new NamedJudge(
        judge.Name,
        judge.Deployment,
        new AzureOpenAIJudge(
            new AzureOpenAIClient(judge.Endpoint, credential),
            judge.Deployment,
            provider.GetRequiredService<ILogger<AzureOpenAIJudge>>(),
            judge.SendsReasoningEffort)))],
    unreadableJudges));
builder.Services.AddSingleton<IWorkItemGate>(
    new AzureDevOpsWorkItemGate(new HttpClient(), settings.AdoOrganizationUrl, settings.AdoProject, credential));
builder.Services.AddSingleton<IEvidenceStore>(
    BlobEvidenceStore.Create(new BlobServiceClient(new Uri(settings.EvidenceBlobEndpoint), credential)));
builder.Services.AddSingleton<IPromptShield>(
    ContentSafetyPromptShield.Create(new HttpClient(), settings.ContentSafetyEndpoint, credential));
builder.Services.AddSingleton<AssessmentStoreFactory>(_ => async cancellationToken =>
{
    var token = await credential.GetTokenAsync(
        new TokenRequestContext([NpgsqlAssessmentStore.TokenAudience]), cancellationToken);
    return new NpgsqlAssessmentStore(
        settings.PostgresHost, HubSettings.StandardsDatabase, settings.PostgresUser, token.Token);
});
builder.Services.AddSingleton<HubAudit>();
builder.Services.AddSingleton<IAssessmentSpoke, AssessmentSpoke>();
// The spoke of the intake drafts for evaluation runs only, with the judge the hub serves
// with or one a run names. It is given no gate to the board: it can write on no card.
builder.Services.AddSingleton<IRegistrationDraftSpoke, RegistrationDraftSpoke>();

builder.Services.AddSingleton<HubProcessor>();
builder.Services.AddSingleton<AuditProcessor>();
builder.Services.AddHostedService<WorkQueueWorker>();
builder.Services.AddHostedService<AuditQueueWorker>();

builder.Build().Run();
