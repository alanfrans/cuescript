using System.Text.Json;

namespace CueScript.Tests;

public class ObsProtocolTests
{
    [Fact]
    public void ParseHello_reads_authentication_challenge_and_salt()
    {
        var json = """
            {
              "op": 0,
              "d": {
                "obsStudioVersion": "30.2.2",
                "obsWebSocketVersion": "5.5.2",
                "rpcVersion": 1,
                "authentication": {
                  "challenge": "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=",
                  "salt": "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI="
                }
              }
            }
            """;
        var hello = ObsProtocol.ParseHello(json);
        Assert.Equal("30.2.2", hello.ObsStudioVersion);
        Assert.Equal("5.5.2", hello.ObsWebSocketVersion);
        Assert.Equal(1, hello.RpcVersion);
        Assert.True(hello.AuthenticationRequired);
        Assert.Equal(ObsAuth.ProtocolExampleChallenge, hello.Challenge);
        Assert.Equal(ObsAuth.ProtocolExampleSalt, hello.Salt);
    }

    [Fact]
    public void ParseHello_without_authentication_does_not_require_a_password()
    {
        var hello = ObsProtocol.ParseHello("""
            {"op":0,"d":{"obsStudioVersion":"30.2.2","obsWebSocketVersion":"5.5.2","rpcVersion":1}}
            """);
        Assert.False(hello.AuthenticationRequired);
        Assert.Null(hello.Challenge);
    }

    [Fact]
    public void BuildIdentify_includes_authentication_when_provided()
    {
        var json = ObsProtocol.BuildIdentify("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(1, document.RootElement.GetProperty("op").GetInt32());
        var data = document.RootElement.GetProperty("d");
        Assert.Equal(1, data.GetProperty("rpcVersion").GetInt32());
        Assert.Equal(0, data.GetProperty("eventSubscriptions").GetInt32());
        Assert.Equal("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=", data.GetProperty("authentication").GetString());
        Assert.DoesNotContain("supersecretpassword", json, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildIdentify_omits_authentication_when_not_required()
    {
        var json = ObsProtocol.BuildIdentify(null);
        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.GetProperty("d").TryGetProperty("authentication", out _));
    }

    [Fact]
    public void ParseIdentified_reads_negotiated_rpc_version()
    {
        var identified = ObsProtocol.ParseIdentified("""{"op":2,"d":{"negotiatedRpcVersion":1}}""");
        Assert.Equal(1, identified.NegotiatedRpcVersion);
    }

    [Fact]
    public void BuildRequest_and_ParseRequestResponse_round_trip_by_requestId()
    {
        var request = ObsProtocol.BuildRequest("SetCurrentProgramScene", "req-123", new { sceneName = "Program" });
        using var requestDoc = JsonDocument.Parse(request);
        Assert.Equal(6, requestDoc.RootElement.GetProperty("op").GetInt32());
        var data = requestDoc.RootElement.GetProperty("d");
        Assert.Equal("SetCurrentProgramScene", data.GetProperty("requestType").GetString());
        Assert.Equal("req-123", data.GetProperty("requestId").GetString());
        Assert.Equal("Program", data.GetProperty("requestData").GetProperty("sceneName").GetString());

        var ok = ObsProtocol.ParseRequestResponse("""
            {
              "op": 7,
              "d": {
                "requestType": "SetCurrentProgramScene",
                "requestId": "req-123",
                "requestStatus": { "result": true, "code": 100 }
              }
            }
            """);
        Assert.True(ok.Success);
        Assert.Equal(100, ok.Code);
        Assert.Equal("req-123", ok.RequestId);

        var fail = ObsProtocol.ParseRequestResponse("""
            {
              "op": 7,
              "d": {
                "requestType": "SetCurrentProgramScene",
                "requestId": "req-123",
                "requestStatus": { "result": false, "code": 608, "comment": "Parameter: sceneName" }
              }
            }
            """);
        Assert.False(fail.Success);
        Assert.Contains("sceneName", fail.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadSceneNames_extracts_sceneName_values()
    {
        using var document = JsonDocument.Parse("""
            {"scenes":[{"sceneIndex":0,"sceneName":"Program"},{"sceneIndex":1,"sceneName":"Message"}]}
            """);
        var names = ObsProtocol.ReadSceneNames(document.RootElement);
        Assert.Equal(new[] { "Program", "Message" }, names);
    }

    [Fact]
    public void Old_config_without_obs_fields_still_loads()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "webPageUrl": "https://example.invalid/page",
              "delaySeconds": 3,
              "triggers": [ { "word": "Song", "scriptPath": "scripts/example-song.ps1" } ]
            }
            """);
        Assert.Equal("localhost", config.Obs.Host);
        Assert.Equal(4455, config.Obs.Port);
        Assert.True(string.IsNullOrEmpty(config.Obs.Password));
        Assert.Equal(ObsActionType.None, config.Triggers[0].ObsAction);
        Assert.True(config.Triggers[0].HasScript);
        Assert.False(config.Triggers[0].HasObsAction);
    }

    [Fact]
    public void Config_round_trips_obs_connection_and_actions()
    {
        var config = AppConfig.LoadFromJson("""
            {
              "obs": { "host": "127.0.0.1", "port": 4455, "password": "secret" },
              "triggers": [
                { "word": "Song", "firstOfSeries": true, "obsAction": "SetCurrentProgramScene", "obsScene": "Program" }
              ]
            }
            """);
        Assert.Equal("127.0.0.1", config.Obs.Host);
        Assert.Equal("secret", config.Obs.Password);
        Assert.Equal(ObsActionType.SetCurrentProgramScene, config.Triggers[0].ObsAction);
        Assert.Equal("Program", config.Triggers[0].ObsScene);
        Assert.True(config.Triggers[0].HasObsAction);
        Assert.True(config.Triggers[0].HasAction);
        Assert.False(config.Triggers[0].HasScript);

        var json = config.ToJson();
        Assert.Contains("\"obsAction\": \"SetCurrentProgramScene\"", json, StringComparison.Ordinal);
        Assert.Contains("\"password\": \"secret\"", json, StringComparison.Ordinal);
        var reloaded = AppConfig.LoadFromJson(json);
        Assert.Equal(ObsActionType.SetCurrentProgramScene, reloaded.Triggers[0].ObsAction);
        Assert.Equal("secret", reloaded.Obs.Password);
    }
}
