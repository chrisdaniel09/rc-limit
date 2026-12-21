using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using RCLimit.BuildingBlocks.Infrastructure.Authorization;
using RCLimit.Modules.Loans.Infrastructure.Controllers;

namespace RCLimit.Modules.Loans.UnitTests;

public class MasterControllerAuthorizationTests
{
    [Theory]
    [InlineData(typeof(LendersController), nameof(LendersController.Create), "masters.lenders.manage")]
    [InlineData(typeof(ParticularTypesController), nameof(ParticularTypesController.Create), "masters.particular_types.manage")]
    [InlineData(typeof(ParticularTypesController), nameof(ParticularTypesController.Update), "masters.particular_types.manage")]
    [InlineData(typeof(PostDisbursementDocumentStatusController), nameof(PostDisbursementDocumentStatusController.Create), "masters.document_statuses.manage")]
    [InlineData(typeof(PostDisbursementDocumentStatusController), nameof(PostDisbursementDocumentStatusController.Update), "masters.document_statuses.manage")]
    [InlineData(typeof(LenderDisbursedToOptionsController), nameof(LenderDisbursedToOptionsController.Create), "masters.disbursed_to_options.manage")]
    public void Master_write_endpoints_require_matching_manage_right(Type controllerType, string methodName, string expectedRight)
    {
        var method = controllerType.GetMethod(methodName);
        Assert.NotNull(method);

        var attribute = method!.GetCustomAttribute<HasRightAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal($"HasRight:{expectedRight}", attribute!.Policy);
    }

    [Theory]
    [InlineData(typeof(LendersController), nameof(LendersController.GetAll))]
    [InlineData(typeof(ParticularTypesController), nameof(ParticularTypesController.GetAll))]
    [InlineData(typeof(PostDisbursementDocumentStatusController), nameof(PostDisbursementDocumentStatusController.GetAll))]
    [InlineData(typeof(LenderDisbursedToOptionsController), nameof(LenderDisbursedToOptionsController.GetAll))]
    public void Master_read_endpoints_allow_authenticated_lookup_without_manage_right(Type controllerType, string methodName)
    {
        Assert.NotNull(controllerType.GetCustomAttribute<AuthorizeAttribute>());

        var method = controllerType.GetMethod(methodName);
        Assert.NotNull(method);
        Assert.Null(method!.GetCustomAttribute<HasRightAttribute>());
    }
}
