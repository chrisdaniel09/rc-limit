using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RCLimit.BuildingBlocks.Contracts.Hateoas;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.BuildingBlocks.Infrastructure.Authorization;
using RCLimit.Modules.Ems.Application.UserLinks;

namespace RCLimit.Modules.Ems.Infrastructure.Controllers;

[ApiController]
[Route("api/v1/ems")]
[Authorize]
public class UserLinksController(ISender sender) : ControllerBase
{
    [HttpGet("me")]
    [HasRight("timetracking.record")]
    public async Task<IActionResult> GetMyProfile(CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var profile = await sender.Send(new GetMyEmsProfileQuery(userId), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = profile,
            Links = [new("/api/v1/ems/me", "self", "GET")]
        });
    }

    [HttpPost("user-links/lookup")]
    [HasRight("employees.manage")]
    public async Task<IActionResult> LookupBatch([FromBody] UserLinksLookupRequest request, CancellationToken cancellationToken = default)
    {
        var links = await sender.Send(new GetUserLinksBatchQuery(request.UserIds ?? []), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = links,
            Links = [new("/api/v1/ems/user-links/lookup", "self", "POST")]
        });
    }

    [HttpPut("user-links/{userId:guid}")]
    [HasRight("employees.manage")]
    public async Task<IActionResult> SetUserLink(Guid userId, [FromBody] SetUserEmployeeRequest request, CancellationToken cancellationToken = default)
    {
        if (request.EmployeeId is { } employeeId)
        {
            var summary = await sender.Send(new LinkUserToEmployeeCommand(userId, employeeId, CurrentUserId()), cancellationToken);
            return Ok(new HateoasResponse<object>
            {
                Data = summary,
                Links = [new($"/api/v1/ems/user-links/{userId}", "self", "PUT")]
            });
        }

        await sender.Send(new UnlinkUserFromEmployeeCommand(userId), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = new { unlinked = true },
            Links = [new($"/api/v1/ems/user-links/{userId}", "self", "PUT")]
        });
    }

    private Guid RequireCurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new ForbiddenException("Invalid or missing user identity.");

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public record UserLinksLookupRequest(List<Guid>? UserIds);
    public record SetUserEmployeeRequest(Guid? EmployeeId);
}
