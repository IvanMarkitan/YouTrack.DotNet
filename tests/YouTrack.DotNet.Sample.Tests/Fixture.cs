using System.Net;

namespace YouTrack.DotNet.Sample.Tests;

/// <summary>
/// Canned YouTrack responses per scenario. Every route the scenario calls in a real run
/// has an entry here, so a missing fixture surfaces as a 404 and fails the test.
/// </summary>
internal static class Fixture
{
    private const string Project = """{"$type":"Project","id":"0-0","shortName":"DEMO","name":"Demo"}""";
    private const string User = """{"$type":"User","id":"2-1","login":"demo","fullName":"Demo User","email":"demo@example.test"}""";

    public static void Configure(string scenario, OfflineYouTrack track)
    {
        switch (scenario)
        {
            case "issues.search":
                track.On(HttpMethod.Get, "/api/issues", $$"""[{"$type":"Issue","id":"1-1","idReadable":"DEMO-1","summary":"First issue","project":{{Project}}}]""");
                break;

            case "issues.read":
                track.On(HttpMethod.Get, "/api/issues/1-1", $$"""
                    {"$type":"Issue","id":"1-1","idReadable":"DEMO-1","summary":"First issue","description":"Body","project":{{Project}},"reporter":{{User}}}
                    """);
                break;

            case "issues.page":
                track.On(HttpMethod.Get, "/api/issues", """[{"$type":"Issue","id":"1-1","idReadable":"DEMO-1"}]""");
                break;

            case "issues.create":
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-100","idReadable":"DEMO-100"}""");
                track.On(HttpMethod.Get, "/api/issues/1-100", """{"$type":"Issue","id":"1-100","idReadable":"DEMO-100","summary":"Created"}""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-100");
                break;

            case "issues.comment":
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-200","idReadable":"DEMO-200"}""");
                track.On(HttpMethod.Post, "/api/issues/1-200/comments", $$"""{"$type":"IssueComment","id":"7-1","text":"Posted","author":{{User}}}""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-200/comments/7-1");
                track.Empty(HttpMethod.Delete, "/api/issues/1-200");
                break;

            case "issues.attachment":
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-300","idReadable":"DEMO-300"}""");
                track.On(HttpMethod.Post, "/api/issues/1-300/attachments", """[{"$type":"IssueAttachment","id":"8-1","name":"sample.txt","size":41}]""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-300/attachments/8-1");
                track.Empty(HttpMethod.Delete, "/api/issues/1-300");
                break;

            case "issues.command":
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-400","idReadable":"DEMO-400"}""");
                track.On(HttpMethod.Post, "/api/commands", """{"$type":"CommandList","commands":[{"description":"State -> Fixed","error":false}],"issues":[{"$type":"Issue","id":"1-400"}]}""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-400");
                break;

            case "issues.link":
                var issueSequence = 500;
                track.On(
                    HttpMethod.Post,
                    "/api/issues",
                    _ =>
                    {
                        var id = issueSequence++;
                        return $$"""{"$type":"Issue","id":"1-{{id}}","idReadable":"DEMO-{{id}}"}""";
                    });
                track.On(HttpMethod.Get, "/api/issueLinkTypes", """[{"$type":"IssueLinkType","id":"92-0","name":"Relates","sourceToTarget":"relates to","targetToSource":"is related to"}]""");
                track.On(HttpMethod.Post, "/api/issues/1-500/links/92-0/issues", """{"$type":"Issue","id":"1-501","idReadable":"DEMO-501"}""");
                track.On(HttpMethod.Get, "/api/issues/1-500/links", """[{"$type":"IssueLink","id":"link-1","direction":"OUTWARD"}]""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-501");
                track.Empty(HttpMethod.Delete, "/api/issues/1-500");
                break;

            case "issues.custom-fields":
                track.On(HttpMethod.Get, "/api/issues/1-1/customFields", "[]");
                break;

            case "issues.work-item":
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-600","idReadable":"DEMO-600"}""");
                track.On(HttpMethod.Post, "/api/issues/1-600/timeTracking/workItems", """{"$type":"IssueWorkItem","id":"9-1","text":"Work","duration":{"$type":"DurationValue","minutes":30}}""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-600/timeTracking/workItems/9-1");
                track.Empty(HttpMethod.Delete, "/api/issues/1-600");
                break;

            case "activities.recent":
                track.On(HttpMethod.Get, "/api/activities", $$"""[{"$type":"CreatedDeletedActivityItem","id":"activity-1","timestamp":1700000000000,"author":{{User}}}]""");
                break;

            case "activities.page":
                track.On(HttpMethod.Get, "/api/activitiesPage", """{"$type":"ActivityCursorPage","id":"page-1","hasAfter":false,"activities":[]}""");
                break;

            case "admin.projects":
                track.On(HttpMethod.Get, "/api/admin/projects", $$"""[{{Project}}]""");
                break;

            case "admin.custom-fields":
                track.On(HttpMethod.Get, "/api/admin/customFieldSettings/customFields", "[]");
                break;

            case "admin.telemetry":
                track.On(HttpMethod.Get, "/api/admin/telemetry", """{"$type":"Telemetry"}""");
                break;

            case "agiles.boards":
                track.On(HttpMethod.Get, "/api/agiles", """[{"$type":"Agile","id":"50-1","name":"Demo board"}]""");
                break;

            case "agiles.sprints":
                track.On(HttpMethod.Get, "/api/agiles", """[{"$type":"Agile","id":"50-1","name":"Demo board"}]""");
                track.On(HttpMethod.Get, "/api/agiles/50-1/sprints", """[{"$type":"Sprint","id":"51-1","name":"Sprint 1","start":1700000000000,"finish":1700100000000}]""");
                break;

            case "articles.list":
                track.On(HttpMethod.Get, "/api/articles", """[{"$type":"Article","id":"70-1","idReadable":"DEMO-A-1","summary":"Guide"}]""");
                break;

            case "articles.read":
                track.On(HttpMethod.Get, "/api/articles", """[{"$type":"Article","id":"70-1"}]""");
                track.On(HttpMethod.Get, "/api/articles/70-1", """{"$type":"Article","id":"70-1","idReadable":"DEMO-A-1","summary":"Guide","content":"Body"}""");
                break;

            case "articles.comments":
                track.On(HttpMethod.Get, "/api/articles", """[{"$type":"Article","id":"70-1"}]""");
                track.On(HttpMethod.Get, "/api/articles/70-1/comments", $$"""[{"$type":"ArticleComment","id":"71-1","text":"Nice","author":{{User}}}]""");
                break;

            case "assigned-roles.list":
                track.On(HttpMethod.Get, "/api/assignedRoles", "[]");
                break;

            case "commands.assist":
                track.On(HttpMethod.Post, "/api/commands/assist", """{"$type":"CommandList","suggestions":[]}""");
                break;

            case "groups.list":
                track.On(HttpMethod.Get, "/api/groups", """[{"$type":"AllUsersGroup","id":"3-1","name":"All Users","usersCount":2}]""");
                break;

            case "groups.members":
                track.On(HttpMethod.Get, "/api/groups", """[{"$type":"AllUsersGroup","id":"3-1","name":"All Users"}]""");
                track.On(HttpMethod.Get, "/api/groups/3-1/users", $$"""[{{User}}]""");
                break;

            case "issue-link-types.list":
                track.On(HttpMethod.Get, "/api/issueLinkTypes", """[{"$type":"IssueLinkType","id":"92-0","name":"Relates","sourceToTarget":"relates to","targetToSource":"is related to"}]""");
                break;

            case "issues.count":
                track.On(HttpMethod.Post, "/api/issuesGetter/count", """{"$type":"IssueCountResponse","count":3,"query":"project: DEMO #Unresolved"}""");
                break;

            case "permissions.list":
                track.On(HttpMethod.Get, "/api/permissions", """[{"$type":"Permission","id":"permission-1","name":"Read Issue"}]""");
                break;

            case "roles.list":
                track.On(HttpMethod.Get, "/api/roles", """[{"$type":"Role","id":"role-1","name":"Developer","description":"Writes code"}]""");
                break;

            case "saved-queries.list":
                track.On(HttpMethod.Get, "/api/savedQueries", "[]");
                break;

            case "saved-queries.create":
                track.On(HttpMethod.Post, "/api/savedQueries", """{"$type":"SavedQuery","id":"60-1","name":"Sample saved query","query":"project: DEMO"}""");
                track.Empty(HttpMethod.Delete, "/api/savedQueries/60-1");
                break;

            case "search.assist":
                track.On(HttpMethod.Post, "/api/search/assist", """{"$type":"SearchSuggestions","query":"pro","suggestions":[]}""");
                break;

            case "tags.list":
                track.On(HttpMethod.Get, "/api/tags", "[]");
                break;

            case "tags.attach":
                track.On(HttpMethod.Post, "/api/tags", """{"$type":"IssueTag","id":"61-1","name":"sample"}""");
                track.On(HttpMethod.Post, "/api/issues", """{"$type":"Issue","id":"1-700","idReadable":"DEMO-700"}""");
                track.On(HttpMethod.Post, "/api/issues/1-700/tags", """{"$type":"IssueTag","id":"61-1","name":"sample"}""");
                track.On(HttpMethod.Get, "/api/issues/1-700/tags", """[{"$type":"IssueTag","id":"61-1","name":"sample"}]""");
                track.Empty(HttpMethod.Delete, "/api/issues/1-700/tags/61-1");
                track.Empty(HttpMethod.Delete, "/api/issues/1-700");
                track.Empty(HttpMethod.Delete, "/api/tags/61-1");
                break;

            case "users.me":
                track.On(HttpMethod.Get, "/api/users/me", """{"$type":"Me","id":"2-1","login":"demo","fullName":"Demo User","email":"demo@example.test"}""");
                break;

            case "users.list":
                track.On(HttpMethod.Get, "/api/users", $$"""[{{User}}]""");
                break;

            case "users.saved-queries":
                track.On(HttpMethod.Get, "/api/users/me", """{"$type":"Me","id":"2-1","login":"demo"}""");
                track.On(HttpMethod.Get, "/api/users/2-1/savedQueries", "[]");
                break;

            case "work-items.report":
                track.On(HttpMethod.Get, "/api/workItems", $$"""[{"$type":"IssueWorkItem","id":"9-1","text":"Work","duration":{"$type":"DurationValue","minutes":30},"author":{{User}}}]""");
                break;

            default:
                throw new InvalidOperationException($"No fixture is defined for scenario '{scenario}'.");
        }
    }
}