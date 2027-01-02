using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 错误码聚合注册表：模块经组合根按前缀登记，宿主构建时校验格式、重复码、前缀归属、元数据完整与同码语义类别一致，
/// 任一失败让宿主启动失败；写出 Problem 前再校验码已登记且语义类别一致。
/// </summary>
public sealed class ProblemCodeRegistryTests
{
    [Fact]
    public async Task ValidModuleRegistrationIsAcceptedAndExposedByTheRegistry()
    {
        await using var host = await ContractTestHost.StartAsync(
            configureBuilder: builder => builder.Services.AddProblemCodes(
                "devices",
                [Definition("devices.not-found", "devices", ProblemCodeCategory.NotFound)]));

        Assert.Contains(host.ProblemCodes.Codes, code => code.Value == "devices.not-found");
    }

    [Theory]
    [InlineData("devices.Not_Kebab")]
    [InlineData("Devices.not-found")]
    [InlineData("devices.not_found")]
    [InlineData("devices.not--found")]
    [InlineData("devices.")]
    public async Task InvalidCodeFormatFailsStartup(string code)
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services.AddProblemCodes(
            "devices",
            [Definition(code, "devices", ProblemCodeCategory.Validation)]));

        Assert.Contains("格式非法", failure.Message, StringComparison.Ordinal);
        Assert.Contains(code, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DuplicateCodeFailsStartup()
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services.AddProblemCodes(
            "platform",
            [Definition("platform.validation-failed", "platform", ProblemCodeCategory.Validation)]));

        Assert.Contains("重复码", failure.Message, StringComparison.Ordinal);
        Assert.Contains("platform.validation-failed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonPlatformPrefixRegisteredTwiceFailsStartup()
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services
            .AddProblemCodes("devices", [Definition("devices.first", "devices", ProblemCodeCategory.Validation)])
            .AddProblemCodes("devices", [Definition("devices.second", "devices", ProblemCodeCategory.Validation)]));

        Assert.Contains("前缀归属", failure.Message, StringComparison.Ordinal);
        Assert.Contains("devices", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodePrefixMismatchFailsStartup()
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services.AddProblemCodes(
            "devices",
            [Definition("platform.other", "devices", ProblemCodeCategory.Validation)]));

        Assert.Contains("前缀归属", failure.Message, StringComparison.Ordinal);
        Assert.Contains("platform.other", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingMetadataFailsStartup()
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services.AddProblemCodes(
            "devices",
            [Definition("devices.example", "devices", ProblemCodeCategory.Validation, description: "")]));

        Assert.Contains("元数据缺失", failure.Message, StringComparison.Ordinal);
        Assert.Contains("devices.example", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SameCodeWithConflictingCategoryFailsStartup()
    {
        var failure = await AssertStartupFailsAsync(builder => builder.Services.AddProblemCodes(
            "platform",
            [Definition("platform.validation-failed", "platform", ProblemCodeCategory.Unexpected)]));

        Assert.Contains("语义类别冲突", failure.Message, StringComparison.Ordinal);
        Assert.Contains("platform.validation-failed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WritingAnUnregisteredCodeFailsTheRequest()
    {
        const string route = ProbeEndpoints.Route + "/unregistered-code";
        await using var host = await ContractTestHost.StartAsync(
            mapEndpoints: app => app.MapGet(route, (HttpContext http) =>
                Result.Fail(new Error(
                    ErrorType.NotFound,
                    new ErrorCode("probe.unregistered"),
                    "Probe is missing.")).ToResponse(http)).AllowAnonymous());

        using var response = await host.Client.GetAsync(route);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.unexpected", root.GetProperty("code").GetString());
        Assert.Contains(
            host.Logs.Snapshot(),
            record => record.Level == LogLevel.Error
                && record.Exception is InvalidOperationException exception
                && exception.Message.Contains("probe.unregistered", StringComparison.Ordinal)
                && exception.Message.Contains("未登记", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WritingACodeWithConflictingCategoryFailsTheRequest()
    {
        const string route = ProbeEndpoints.Route + "/category-mismatch";
        await using var host = await ContractTestHost.StartAsync(
            mapEndpoints: app => app.MapGet(route, (HttpContext http) =>
                Result.Fail(new Error(
                    ErrorType.Unexpected,
                    ProbeProblemCodes.NotFound,
                    "Probe is missing.")).ToResponse(http)).AllowAnonymous());

        using var response = await host.Client.GetAsync(route);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("platform.unexpected", root.GetProperty("code").GetString());
        Assert.Contains(
            host.Logs.Snapshot(),
            record => record.Level == LogLevel.Error
                && record.Exception is InvalidOperationException exception
                && exception.Message.Contains("probe.not-found", StringComparison.Ordinal)
                && exception.Message.Contains("语义类别不一致", StringComparison.Ordinal));
    }

    private static ProblemCodeDefinition Definition(
        string code,
        string prefix,
        ProblemCodeCategory category,
        string description = "Test error code.") =>
        new(new ErrorCode(code), prefix, description, category);

    private static async Task<InvalidOperationException> AssertStartupFailsAsync(
        Action<WebApplicationBuilder> configureBuilder) =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ContractTestHost.StartAsync(configureBuilder: configureBuilder));
}
