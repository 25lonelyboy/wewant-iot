using System.Security.Cryptography;
using System.Text;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Domain.Sessions;

namespace WeWant.Iot.PlatformGovernance.Tests.Domain;

public sealed class SessionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Idle = TimeSpan.FromHours(8);
    private static readonly TimeSpan Absolute = TimeSpan.FromDays(7);

    [Fact]
    public void SessionRefreshWindowIsHalfOpenOnIdleAndAbsoluteDeadlines()
    {
        var session = AuthSession.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), Now, Absolute);

        Assert.True(session.CanRefreshAt(Now, Idle));
        Assert.True(session.CanRefreshAt(Now.AddHours(8).AddTicks(-1), Idle));
        Assert.False(session.CanRefreshAt(Now.AddHours(8), Idle));
        Assert.False(session.CanRefreshAt(Now.AddDays(7), Idle));
        Assert.Equal(Now.AddDays(7), session.AbsoluteExpiresAt);
    }

    [Fact]
    public void RevokedSessionCannotRefreshOrBeRevokedTwice()
    {
        var session = AuthSession.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), Now, Absolute);

        session.Revoke(Now.AddMinutes(1), SessionRevocationReason.Logout);
        session.Revoke(Now.AddMinutes(2), SessionRevocationReason.PasswordChanged);

        Assert.Equal(Now.AddMinutes(1), session.RevokedAt);
        Assert.Equal(StableCodes.ToCode(SessionRevocationReason.Logout), session.RevocationReason);
        Assert.False(session.CanRefreshAt(Now.AddMinutes(3), Idle));
        Assert.Throws<InvalidOperationException>(() => session.MarkRefreshed(Now.AddMinutes(3), Idle));
    }

    [Fact]
    public void RefreshTokenLifecycleTracksUseSuccessorAndExpiry()
    {
        var hash = new byte[RefreshTokenHash.HashBytes];
        var token = RefreshToken.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), hash, Now, Now.AddHours(8));
        var successorId = Guid.Parse("00000000-0000-0000-0000-000000000004");

        Assert.True(token.IsUsableAt(Now));
        Assert.True(token.IsUsableAt(Now.AddHours(8).AddTicks(-1)));
        Assert.False(token.IsUsableAt(Now.AddHours(8)));

        token.MarkUsed(Now.AddMinutes(1), successorId, "protected-successor", TimeSpan.FromSeconds(30));

        Assert.Equal(Now.AddMinutes(1), token.UsedAt);
        Assert.Equal(successorId, token.SuccessorId);
        Assert.False(token.IsUsableAt(Now.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(
            () => token.MarkUsed(Now.AddMinutes(2), successorId, "protected-successor", TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void RotationGraceWindowIsHalfOpenAndCanBeCleared()
    {
        var hash = new byte[RefreshTokenHash.HashBytes];
        var token = RefreshToken.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), hash, Now, Now.AddHours(8));
        var successorId = Guid.Parse("00000000-0000-0000-0000-000000000004");

        Assert.False(token.HasUsableGraceAt(Now));

        token.MarkUsed(Now.AddMinutes(1), successorId, "protected-successor", TimeSpan.FromSeconds(30));

        Assert.Equal("protected-successor", token.GraceTokenCiphertext);
        Assert.Equal(Now.AddMinutes(1).AddSeconds(30), token.GraceExpiresAt);
        Assert.True(token.HasUsableGraceAt(Now.AddMinutes(1)));
        Assert.True(token.HasUsableGraceAt(Now.AddMinutes(1).AddSeconds(30).AddTicks(-1)));
        Assert.False(token.HasUsableGraceAt(Now.AddMinutes(1).AddSeconds(30)));

        token.ClearGraceMaterial();

        Assert.Null(token.GraceTokenCiphertext);
        Assert.Null(token.GraceExpiresAt);
        Assert.False(token.HasUsableGraceAt(Now.AddMinutes(1)));
    }

    [Fact]
    public void RevokingTokenDropsGraceMaterial()
    {
        var hash = new byte[RefreshTokenHash.HashBytes];
        var token = RefreshToken.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), hash, Now, Now.AddHours(8));
        token.MarkUsed(Now.AddMinutes(1), Guid.Parse("00000000-0000-0000-0000-000000000004"), "protected-successor", TimeSpan.FromSeconds(30));

        token.Revoke(Now.AddMinutes(1).AddSeconds(5));

        Assert.Equal(Now.AddMinutes(1).AddSeconds(5), token.RevokedAt);
        Assert.Null(token.GraceTokenCiphertext);
        Assert.Null(token.GraceExpiresAt);
        Assert.False(token.HasUsableGraceAt(Now.AddMinutes(1).AddSeconds(6)));
    }

    [Fact]
    public void MarkUsedRejectsMissingGraceMaterialOrNonPositiveGrace()
    {
        var hash = new byte[RefreshTokenHash.HashBytes];
        var token = RefreshToken.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), hash, Now, Now.AddHours(8));
        var successorId = Guid.Parse("00000000-0000-0000-0000-000000000004");

        Assert.Throws<ArgumentException>(
            () => token.MarkUsed(Now, successorId, " ", TimeSpan.FromSeconds(30)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => token.MarkUsed(Now, successorId, "protected-successor", TimeSpan.Zero));
        Assert.Null(token.UsedAt);
    }

    [Fact]
    public void RefreshTokenHashUsesSha256()
    {
        var hash = RefreshTokenHash.Compute("abc");

        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Convert.ToHexString(hash).ToLowerInvariant());
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes("abc")), hash);
    }
}
