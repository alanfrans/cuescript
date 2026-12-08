namespace ObsScript.Tests;

public class ObsAuthTests
{
    [Fact]
    public void Authentication_string_matches_the_official_Hello_example_inputs()
    {
        // Password, salt, and challenge are the published examples in
        // obs-websocket protocol.md ("Creating an authentication string" / Hello op 0).
        // The expected value is the documented algorithm applied to that triple:
        // base64(sha256(base64(sha256(password + salt)) + challenge)).
        var actual = ObsAuth.CreateAuthenticationString(
            ObsAuth.ProtocolExamplePassword,
            ObsAuth.ProtocolExampleSalt,
            ObsAuth.ProtocolExampleChallenge);

        Assert.Equal(ObsAuth.ProtocolExampleAuthentication, actual);
        Assert.Equal("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=", actual);
    }

    [Fact]
    public void Different_passwords_produce_different_strings()
    {
        var first = ObsAuth.CreateAuthenticationString("one", "salt", "challenge");
        var second = ObsAuth.CreateAuthenticationString("two", "salt", "challenge");
        Assert.NotEqual(first, second);
    }
}
