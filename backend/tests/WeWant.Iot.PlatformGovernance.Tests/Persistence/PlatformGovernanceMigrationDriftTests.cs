using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using WeWant.Iot.PlatformGovernance.Infrastructure.Persistence;

namespace WeWant.Iot.PlatformGovernance.Tests.Persistence;

public sealed class PlatformGovernanceMigrationDriftTests
{
    [Fact]
    public void ModelHasNoChangesBeyondTheLatestMigration()
    {
        var options = new DbContextOptionsBuilder<PlatformGovernanceDbContext>()
            .UsePlatformGovernanceNpgsql("Host=localhost;Database=wewant_design")
            .Options;
        using var context = new PlatformGovernanceDbContext(options);

        var migrationsAssembly = context.GetService<IMigrationsAssembly>();
        Assert.NotNull(migrationsAssembly.ModelSnapshot);

        var snapshotModel = migrationsAssembly.ModelSnapshot!.Model;
        if (snapshotModel is IMutableModel mutableModel)
        {
            snapshotModel = mutableModel.FinalizeModel();
        }

        snapshotModel = context.GetService<IModelRuntimeInitializer>().Initialize(
            snapshotModel,
            designTime: true,
            validationLogger: null);

        var differ = context.GetService<IMigrationsModelDiffer>();
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;

        var hasDifferences = differ.HasDifferences(
            snapshotModel.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        Assert.False(
            hasDifferences,
            "EF 模型与最新迁移快照不一致，请生成新迁移并一并提交。");
    }
}
