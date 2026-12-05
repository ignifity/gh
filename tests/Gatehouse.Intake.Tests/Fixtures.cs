namespace Gatehouse.Intake.Tests;

/// <summary>
/// Service hook payloads as the Web Hooks consumer really sends them. AISystemEntersDrafting
/// is the first real delivery, captured from the subscription history on 3 November 2026
/// (work item 3 moving New to Drafting), with names, emails and ids replaced per the
/// synthetic data rule; the structure, field set and value types are verbatim. Notable:
/// the top level id is the delivery id, resource.id is the update id, workItemId is
/// populated, System.Rev old and new values are numbers, revisedBy is a full identity
/// object with displayName, message and detailedMessage are null with messagesToSend none,
/// and revisedDate is the 9999 placeholder. The other payloads are invented in that shape.
/// </summary>
public static class Fixtures
{
    /// <summary>An AISystem moving New to Drafting: the first assessment trigger. The real delivery, content replaced.</summary>
    public const string AISystemEntersDrafting =
        """
        {
          "subscriptionId": "11111111-2222-3333-4444-555555555555",
          "notificationId": 1,
          "id": "b7f4f097-cafe-43a2-8dd0-f762a14029fe",
          "eventType": "workitem.updated",
          "publisherId": "tfs",
          "message": null,
          "detailedMessage": null,
          "resource": {
            "id": 2,
            "workItemId": 3,
            "rev": 2,
            "revisedBy": {
              "id": "99999999-8888-7777-6666-555555555555",
              "name": "R. Reviewer <reviewer@cloudagile.example>",
              "displayName": "R. Reviewer",
              "url": "https://spsprodcca1.vssps.visualstudio.com/A00000000-0000-0000-0000-000000000000/_apis/Identities/99999999-8888-7777-6666-555555555555",
              "_links": {
                "avatar": { "href": "https://dev.azure.com/cloudagile-inc/_apis/GraphProfile/MemberAvatars/aad.ZmFrZQ" }
              },
              "uniqueName": "reviewer@cloudagile.example",
              "imageUrl": "https://dev.azure.com/cloudagile-inc/_apis/GraphProfile/MemberAvatars/aad.ZmFrZQ",
              "descriptor": "aad.ZmFrZQ"
            },
            "revisedDate": "9999-01-01T00:00:00Z",
            "fields": {
              "System.Rev": { "oldValue": 1, "newValue": 2 },
              "System.AuthorizedDate": { "oldValue": "2026-11-03T19:48:27.25Z", "newValue": "2026-11-03T19:53:28.41Z" },
              "System.RevisedDate": { "oldValue": "2026-11-03T19:53:28.41Z", "newValue": "9999-01-01T00:00:00Z" },
              "System.State": { "oldValue": "New", "newValue": "Drafting" },
              "System.Reason": { "oldValue": "Moved to state New", "newValue": "Moved to state Drafting" },
              "System.ChangedDate": { "oldValue": "2026-11-03T19:48:27.25Z", "newValue": "2026-11-03T19:53:28.41Z" },
              "System.Watermark": { "oldValue": 9, "newValue": 10 },
              "Microsoft.VSTS.Common.StateChangeDate": { "oldValue": "2026-11-03T19:48:27.25Z", "newValue": "2026-11-03T19:53:28.41Z" },
              "Microsoft.VSTS.Common.ActivatedDate": { "newValue": "2026-11-03T19:53:28.41Z" },
              "Microsoft.VSTS.Common.ActivatedBy": { "newValue": "R. Reviewer <reviewer@cloudagile.example>" }
            },
            "_links": {
              "self": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/updates/2" },
              "workItemUpdates": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/updates" },
              "parent": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3" },
              "html": { "href": "https://dev.azure.com/cloudagile-inc/web/wi.aspx?pcguid=c1c1c1c1-0000-0000-0000-000000000001&id=3" }
            },
            "url": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/updates/2",
            "revision": {
              "id": 3,
              "rev": 2,
              "fields": {
                "System.AreaPath": "Gatehouse",
                "System.TeamProject": "Gatehouse",
                "System.IterationPath": "Gatehouse",
                "System.WorkItemType": "AISystem",
                "System.State": "Drafting",
                "System.Reason": "Moved to state Drafting",
                "System.CreatedDate": "2026-11-03T19:48:27.25Z",
                "System.CreatedBy": "R. Reviewer <reviewer@cloudagile.example>",
                "System.ChangedDate": "2026-11-03T19:53:28.41Z",
                "System.ChangedBy": "R. Reviewer <reviewer@cloudagile.example>",
                "System.CommentCount": 0,
                "System.Title": "Gatehouse",
                "Microsoft.VSTS.Common.StateChangeDate": "2026-11-03T19:53:28.41Z",
                "Microsoft.VSTS.Common.ActivatedDate": "2026-11-03T19:53:28.41Z",
                "Microsoft.VSTS.Common.ActivatedBy": "R. Reviewer <reviewer@cloudagile.example>",
                "Custom.GatehouseSystemOwner": "R. Reviewer <reviewer@cloudagile.example>",
                "Custom.GatehouseRiskTier": "Level II",
                "Custom.GatehouseFrameworks": "Directive on ADM;Policy on Service and Digital",
                "Custom.GatehouseIntendedUse": "Assesses registered AI systems against Government of Canada requirements with a human reviewer at every gate."
              },
              "multilineFieldsFormat": {
                "Custom.GatehouseIntendedUse": "html"
              },
              "_links": {
                "self": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/revisions/2" },
                "workItemRevisions": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/revisions" },
                "parent": { "href": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3" }
              },
              "url": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/3/revisions/2"
            }
          },
          "resourceVersion": "1.0",
          "resourceContainers": {
            "collection": { "id": "c1c1c1c1-0000-0000-0000-000000000001", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "account": { "id": "c1c1c1c1-0000-0000-0000-000000000002", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "project": { "id": "aaaa1111-bbbb-2222-cccc-333344445555", "baseUrl": "https://dev.azure.com/cloudagile-inc/" }
          },
          "createdDate": "2026-11-03T19:53:35.674242Z"
        }
        """;

    /// <summary>The same work item approved at the gate; the phase comes from the work item field.</summary>
    public const string AISystemApproved =
        """
        {
          "subscriptionId": "11111111-2222-3333-4444-555555555555",
          "notificationId": 21,
          "id": "f9e8d7c6-b5a4-9382-7160-0f1e2d3c4b5a",
          "eventType": "workitem.updated",
          "publisherId": "tfs",
          "message": { "text": "AI System #7 (Gatehouse itself) updated by R. Reviewer" },
          "detailedMessage": { "text": "AI System #7 (Gatehouse itself) updated by R. Reviewer" },
          "resource": {
            "id": 5,
            "workItemId": 7,
            "rev": 5,
            "revisedBy": {
              "id": "99999999-8888-7777-6666-555555555555",
              "displayName": "R. Reviewer",
              "uniqueName": "reviewer@cloudagile.example"
            },
            "revisedDate": "2026-11-10T09:30:00.000Z",
            "fields": {
              "System.Rev": { "oldValue": "4", "newValue": "5" },
              "System.State": { "oldValue": "Awaiting approval", "newValue": "Approved" }
            },
            "revision": {
              "id": 7,
              "rev": 5,
              "fields": {
                "System.TeamProject": "Gatehouse",
                "System.WorkItemType": "AISystem",
                "System.State": "Approved",
                "System.Title": "Gatehouse itself",
                "Custom.GatehousePhase": 1,
                "Custom.GatehouseRunID": "run-0011223344556677"
              },
              "url": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/7/revisions/5"
            },
            "url": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/7/updates/5"
          },
          "resourceVersion": "1.0",
          "resourceContainers": {
            "collection": { "id": "c1c1c1c1-0000-0000-0000-000000000001", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "account": { "id": "c1c1c1c1-0000-0000-0000-000000000002", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "project": { "id": "aaaa1111-bbbb-2222-cccc-333344445555", "baseUrl": "https://dev.azure.com/cloudagile-inc/" }
          },
          "createdDate": "2026-11-10T09:30:01.000Z"
        }
        """;

    /// <summary>A work item created straight into a trigger state, the rare path.</summary>
    public const string RequirementCreatedInDrafting =
        """
        {
          "subscriptionId": "11111111-2222-3333-4444-555555555555",
          "notificationId": 4,
          "id": "12345678-9abc-def0-1234-56789abcdef0",
          "eventType": "workitem.created",
          "publisherId": "tfs",
          "message": { "text": "Requirement #9 (Expiry reminders) created by R. Reviewer" },
          "detailedMessage": { "text": "Requirement #9 (Expiry reminders) created by R. Reviewer" },
          "resource": {
            "id": 9,
            "rev": 1,
            "fields": {
              "System.AreaPath": "Gatehouse",
              "System.TeamProject": "Gatehouse",
              "System.WorkItemType": "Requirement",
              "System.State": "Drafting",
              "System.Title": "Expiry reminders",
              "System.CreatedBy": "R. Reviewer"
            },
            "url": "https://dev.azure.com/cloudagile-inc/aaaa1111-bbbb-2222-cccc-333344445555/_apis/wit/workItems/9"
          },
          "resourceVersion": "1.0",
          "resourceContainers": {
            "collection": { "id": "c1c1c1c1-0000-0000-0000-000000000001", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "account": { "id": "c1c1c1c1-0000-0000-0000-000000000002", "baseUrl": "https://dev.azure.com/cloudagile-inc/" },
            "project": { "id": "aaaa1111-bbbb-2222-cccc-333344445555", "baseUrl": "https://dev.azure.com/cloudagile-inc/" }
          },
          "createdDate": "2026-11-09T16:00:00.000Z"
        }
        """;

    /// <summary>The trigger rules exactly as infra/05-appconfig.bicep seeds them.</summary>
    public const string SeededRules =
        """
        [
          { "workItemType": "AISystem", "toState": "Drafting", "eventType": "AssessmentRequested", "phase": 1 },
          { "workItemType": "AISystem", "toState": "Approved", "eventType": "GateApproved" },
          { "workItemType": "AISystem", "toState": "Rejected", "eventType": "DraftRejected" },
          { "workItemType": "Requirement", "toState": "Drafting", "eventType": "RequirementRequested", "phase": 1 },
          { "workItemType": "Requirement", "toState": "Approved", "eventType": "GateApproved" },
          { "workItemType": "Requirement", "toState": "Rejected", "eventType": "DraftRejected" }
        ]
        """;
}
