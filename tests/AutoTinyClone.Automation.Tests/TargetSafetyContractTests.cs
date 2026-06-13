using AutoTinyClone.Automation;
using AutoTinyClone.Vision;

namespace AutoTinyClone.Automation.Tests;

public class TargetSafetyContractTests
{
    [Fact]
    public void VisionResult_carries_frame_id_and_target_token()
    {
        var token = TargetToken.Window("euler-plugin-main", generation: 7, mapperRevision: 11, bindingObjectId: "binding-1", captureProfileId: "print-window");

        var result = new VisionResult("frame-42", token, new MappedPoint(12, 34), confidence: 0.91);

        Assert.Equal("frame-42", result.FrameId);
        Assert.Equal(token, result.TargetToken);
        Assert.Equal(11, result.TargetToken.MapperRevision);
        Assert.Equal("binding-1", result.TargetToken.BindingObjectId);
        Assert.Equal("print-window", result.TargetToken.CaptureProfileId);
        Assert.True(result.TargetToken.CreatedAt <= DateTimeOffset.UtcNow);
    }

    [Fact]
    public void Target_type_includes_browser_for_future_bridge_profiles()
    {
        var token = TargetToken.Browser("profile-default");

        Assert.Equal(TargetType.Browser, token.TargetType);
        Assert.Equal("profile-default", token.TargetId);
    }

    [Theory]
    [MemberData(nameof(MismatchedTokens))]
    public async Task Input_rejects_target_token_mismatches(TargetToken expected, TargetToken frameToken)
    {
        var input = new MockInputDriver(new TargetSafetyGuard());
        var frame = TargetFrame.Create("frame-1", frameToken);

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            input.ClickAsync(expected, frame, new MappedPoint(1, 2)).AsTask());

        Assert.Empty(input.Clicks);
    }

    [Fact]
    public async Task Input_rejects_stale_frame()
    {
        var token = TargetToken.Desktop(mapperRevision: 3);
        var guard = new TargetSafetyGuard(maxFrameAge: TimeSpan.FromMilliseconds(50));
        var input = new MockInputDriver(guard);
        var frame = TargetFrame.Create("old-frame", token, DateTimeOffset.UtcNow.AddSeconds(-1));

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            input.ClickAsync(token, frame, new MappedPoint(1, 2)).AsTask());

        Assert.Empty(input.Clicks);
    }

    [Fact]
    public async Task Window_target_without_binding_fails_closed()
    {
        var token = TargetToken.Window("euler-plugin-main", generation: 1, mapperRevision: 3);
        var input = new MockInputDriver(new TargetSafetyGuard());
        var frame = TargetFrame.Create("frame-1", token);

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            input.ClickAsync(token, frame, new MappedPoint(10, 20)).AsTask());

        Assert.Empty(input.Clicks);
    }

    [Fact]
    public async Task Window_target_never_falls_back_to_desktop_frame()
    {
        var window = TargetToken.Window("euler-plugin-main", generation: 1, mapperRevision: 3);
        var desktop = TargetToken.Desktop(mapperRevision: 3);
        var input = new MockInputDriver(new TargetSafetyGuard());
        var frame = TargetFrame.Create("frame-1", desktop);

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            input.ClickAsync(window, frame, new MappedPoint(10, 20), WindowBinding.Bound(window)).AsTask());

        Assert.Empty(input.Clicks);
    }

    [Fact]
    public async Task Mobile_session_is_keyed_by_serial()
    {
        var token = TargetToken.Mobile("R58N123ABC", generation: 2, mapperRevision: 5);
        var otherToken = TargetToken.Mobile("R58N999XYZ", generation: 2, mapperRevision: 5);
        var guard = new TargetSafetyGuard();
        var matchingSession = DeviceSession.Bound(token);
        var otherSession = DeviceSession.Bound(otherToken);

        guard.EnsureDeviceSession(token, matchingSession);
        Assert.Equal("R58N123ABC", matchingSession.Serial);
        Assert.DoesNotContain(typeof(DeviceSession).GetProperties(), property => property.Name.Contains("Port", StringComparison.OrdinalIgnoreCase));

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            guard.EnsureDeviceSessionAsync(token, otherSession).AsTask());
    }

    [Fact]
    public async Task Deny_by_default_drivers_reject_real_input_window_and_device_operations()
    {
        var token = TargetToken.Window("euler-plugin-main", generation: 1, mapperRevision: 3);
        var frame = TargetFrame.Create("frame-1", token);

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            new DenyByDefaultInputDriver().ClickAsync(token, frame, new MappedPoint(1, 2)).AsTask());

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            new DenyByDefaultWindowDriver().BindAsync(token).AsTask());

        await Assert.ThrowsAsync<TargetSafetyException>(() =>
            new DenyByDefaultDeviceDriver().OpenSessionAsync(TargetToken.Mobile("R58N123ABC")).AsTask());
    }

    public static TheoryData<TargetToken, TargetToken> MismatchedTokens()
    {
        var expected = TargetToken.Desktop(mapperRevision: 3);

        return new TheoryData<TargetToken, TargetToken>
        {
            { expected, new TargetToken("other-target", TargetType.Desktop, expected.Generation, expected.MapperRevision) },
            { expected, TargetToken.Mobile("desktop-is-not-mobile", generation: expected.Generation, mapperRevision: expected.MapperRevision) },
            { expected, new TargetToken(expected.TargetId, expected.TargetType, expected.Generation + 1, expected.MapperRevision) },
            { expected, new TargetToken(expected.TargetId, expected.TargetType, expected.Generation, expected.MapperRevision + 1) },
        };
    }
}