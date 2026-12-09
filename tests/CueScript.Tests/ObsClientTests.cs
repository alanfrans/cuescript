namespace CueScript.Tests;

public class ObsClientTests
{
    [Fact]
    public async Task TestConnection_handshakes_and_returns_version_and_scenes()
    {
        await using var server = new FakeObsWebSocketServer();
        server.Start();
        await using var client = new ObsClient();
        client.Configure(new ObsConnectionOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Password = ObsAuth.ProtocolExamplePassword
        });

        var info = await client.TestConnectionAsync();

        Assert.Equal("30.2.2", info.ObsStudioVersion);
        Assert.Equal("5.5.2", info.ObsWebSocketVersion);
        Assert.Equal(new[] { "Worship", "Sermon", "Announcements" }, info.Scenes);
        Assert.Equal(ObsAuth.ProtocolExampleAuthentication, server.LastIdentifyAuthentication);
        Assert.Contains("GetVersion", server.ReceivedRequestTypes);
        Assert.Contains("GetSceneList", server.ReceivedRequestTypes);
        Assert.Contains("30.2.2", info.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Connects_without_a_password_when_OBS_does_not_require_authentication()
    {
        await using var server = new FakeObsWebSocketServer { RequireAuthentication = false };
        server.Start();
        await using var client = new ObsClient();
        client.Configure(new ObsConnectionOptions { Host = "127.0.0.1", Port = server.Port, Password = null });

        var info = await client.TestConnectionAsync();
        Assert.Equal("30.2.2", info.ObsStudioVersion);
        Assert.Null(server.LastIdentifyAuthentication);
    }

    [Fact]
    public async Task Switch_scene_and_show_source_send_the_expected_requests()
    {
        await using var server = new FakeObsWebSocketServer();
        server.Start();
        await using var client = new ObsClient();
        client.Configure(new ObsConnectionOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Password = ObsAuth.ProtocolExamplePassword
        });

        var logs = new List<string>();
        await client.ExecuteAsync(
            new TriggerMapping
            {
                Word = "Song",
                ObsAction = ObsActionType.SetCurrentProgramScene,
                ObsScene = "Worship"
            },
            logs.Add);

        await client.ExecuteAsync(
            new TriggerMapping
            {
                Word = "Announcements",
                ObsAction = ObsActionType.ShowSource,
                ObsScene = "Worship",
                ObsSource = "Lower Third"
            },
            logs.Add);

        Assert.Contains(logs, line => line.Contains("Worship", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Lower Third", StringComparison.Ordinal));
        Assert.Contains("SetCurrentProgramScene", server.ReceivedRequestTypes);
        Assert.Contains("GetSceneItemId", server.ReceivedRequestTypes);
        Assert.Contains("SetSceneItemEnabled", server.ReceivedRequestTypes);
    }

    [Fact]
    public async Task Wrong_password_is_reported_without_throwing_to_the_caller_of_ExecuteAsync()
    {
        await using var server = new FakeObsWebSocketServer();
        server.Start();
        await using var client = new ObsClient();
        client.Configure(new ObsConnectionOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Password = "not-the-password"
        });

        var logs = new List<string>();
        await client.ExecuteAsync(
            new TriggerMapping { Word = "Song", ObsAction = ObsActionType.StartStream },
            logs.Add);

        Assert.Single(logs);
        Assert.Contains("authentication", logs[0], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not-the-password", logs[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreachable_OBS_is_logged_as_not_reachable()
    {
        await using var client = new ObsClient();
        client.Configure(new ObsConnectionOptions { Host = "127.0.0.1", Port = 1 });
        var logs = new List<string>();
        await client.ExecuteAsync(
            new TriggerMapping { Word = "Song", ObsAction = ObsActionType.StartStream },
            logs.Add);
        Assert.Single(logs);
        Assert.Contains("not reachable", logs[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("127.0.0.1:1", logs[0], StringComparison.Ordinal);
    }

    [Fact]
    public void HasAction_is_true_for_obs_only_triggers_and_increments_the_count()
    {
        var session = new ServiceSession { Delay = TimeSpan.Zero };
        session.LoadLines(
            ["Song #142 Worthy, You Are Worthy"],
            [new TriggerMapping { Word = "Song", ObsAction = ObsActionType.SetCurrentProgramScene, ObsScene = "Worship" }]);
        Assert.True(session.Lines[0].HasObsAction);
        Assert.True(session.Lines[0].HasAction);
        Assert.False(session.Lines[0].HasScript);

        var t0 = new DateTime(2026, 12, 3, 21, 0, 0, DateTimeKind.Utc);
        session.Select(0, t0);
        session.Tick(t0);
        Assert.Equal(1, session.Lines[0].RunCount);
        Assert.True(session.Lines[0].ShowCount);
    }
}
