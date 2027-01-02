using System.Text.Json;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal static class AuthAssertions
{
    public static SecurityEvent AssertEvent(
        SecurityEvent securityEvent,
        SecurityEventType eventType,
        SecurityEventOutcome outcome,
        Guid? accountId,
        SecurityEventSource source,
        SecurityEventReason? reason)
    {
        Assert.Equal(StableCodes.ToCode(eventType), securityEvent.EventType);
        Assert.Equal(outcome, securityEvent.Outcome);
        Assert.Equal(accountId, securityEvent.AccountId);
        Assert.Equal(source, securityEvent.Source);
        if (reason is null)
        {
            Assert.Null(securityEvent.Detail);
        }
        else
        {
            using var detail = JsonDocument.Parse(securityEvent.Detail!);
            Assert.Equal(StableCodes.ToCode(reason.Value), detail.RootElement.GetProperty("reason").GetString());
        }

        return securityEvent;
    }

    public static Error AssertFailed<T>(Result<T> result, ErrorType type, ErrorCode code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(type, result.Error!.Type);
        Assert.Equal(code, result.Error.Code);
        return result.Error;
    }

    public static Error AssertFailed(Result result, ErrorType type, ErrorCode code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(type, result.Error!.Type);
        Assert.Equal(code, result.Error.Code);
        return result.Error;
    }
}
