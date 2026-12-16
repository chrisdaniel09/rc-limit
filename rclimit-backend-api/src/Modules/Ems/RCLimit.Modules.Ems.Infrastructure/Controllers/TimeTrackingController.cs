using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RCLimit.BuildingBlocks.Contracts.Auth;
using RCLimit.BuildingBlocks.Contracts.Hateoas;
using RCLimit.BuildingBlocks.Domain.Exceptions;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.BuildingBlocks.Infrastructure.Auth;
using RCLimit.BuildingBlocks.Infrastructure.Authorization;
using RCLimit.Modules.Ems.Application.TimeTracking;

namespace RCLimit.Modules.Ems.Infrastructure.Controllers;

[ApiController]
[Route("api/v1/ems/time-tracking")]
[Authorize]
public class TimeTrackingController(
    ISender sender,
    IOptions<AuthOptions> authOptions) : ControllerBase
{
    [HttpGet("me")]
    [HasRight("timetracking.record")]
    public async Task<IActionResult> GetMyStatus(CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var status = await sender.Send(new GetMyTimeStatusQuery(userId), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = status,
            Links =
            [
                new("/api/v1/ems/time-tracking/me", "self", "GET"),
                new("/api/v1/ems/time-tracking/me/clock-in", "clock-in", "POST"),
                new("/api/v1/ems/time-tracking/me/clock-out", "clock-out", "POST"),
                new("/api/v1/ems/time-tracking/me/entries", "entries", "GET"),
            ]
        });
    }

    [HttpPost("me/clock-in")]
    [HasRight("timetracking.record")]
    public async Task<IActionResult> ClockIn(CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var ip = RequestHostResolver.ClientIp(HttpContext, authOptions.Value);
        var entry = await sender.Send(new ClockInCommand(userId, ip), cancellationToken);
        return Created($"/api/v1/ems/time-tracking/me/entries", new HateoasResponse<object>
        {
            Data = entry,
            Links =
            [
                new("/api/v1/ems/time-tracking/me", "status", "GET"),
                new("/api/v1/ems/time-tracking/me/clock-out", "clock-out", "POST"),
            ]
        });
    }

    [HttpPost("me/clock-out")]
    [HasRight("timetracking.record")]
    public async Task<IActionResult> ClockOut(CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var ip = RequestHostResolver.ClientIp(HttpContext, authOptions.Value);
        var entry = await sender.Send(new ClockOutCommand(userId, ip), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = entry,
            Links =
            [
                new("/api/v1/ems/time-tracking/me", "status", "GET"),
                new("/api/v1/ems/time-tracking/me/clock-in", "clock-in", "POST"),
            ]
        });
    }

    [HttpGet("me/entries")]
    [HasRight("timetracking.record")]
    public async Task<IActionResult> GetMyEntries(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PageQuery.DefaultPageSize,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var paging = new PageQuery(page, pageSize, null, null, null);
        var result = await sender.Send(new GetMyTimeEntriesQuery(userId, paging, fromDate, toDate), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = result.Items,
            Meta = new PageMeta(result.Page, result.PageSize, result.TotalCount, result.TotalPages),
            Links = [new("/api/v1/ems/time-tracking/me/entries", "self", "GET")]
        });
    }

    [HttpGet("entries")]
    [HasRight("timetracking.view_all")]
    public async Task<IActionResult> GetAllEntries(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PageQuery.DefaultPageSize,
        [FromQuery] Guid? employeeId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var paging = new PageQuery(page, pageSize, null, null, null);
        var result = await sender.Send(new GetTimeEntriesQuery(paging, employeeId, fromDate, toDate, status), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = result.Items,
            Meta = new PageMeta(result.Page, result.PageSize, result.TotalCount, result.TotalPages),
            Links = [new("/api/v1/ems/time-tracking/entries", "self", "GET")]
        });
    }

    private Guid RequireCurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new ForbiddenException("Invalid or missing user identity.");
}
