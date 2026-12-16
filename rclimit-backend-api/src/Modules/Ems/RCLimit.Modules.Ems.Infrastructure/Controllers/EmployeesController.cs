using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RCLimit.BuildingBlocks.Contracts.Hateoas;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.BuildingBlocks.Infrastructure.Authorization;
using RCLimit.Modules.Ems.Application.Employees;

namespace RCLimit.Modules.Ems.Infrastructure.Controllers;

[ApiController]
[Route("api/v1/ems/employees")]
[Authorize]
public class EmployeesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [HasRight("employees.manage")]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PageQuery.DefaultPageSize,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = null,
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var paging = new PageQuery(page, pageSize, sortBy, sortDir, search);
        var result = await sender.Send(new GetEmployeesQuery(paging, isActive), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = result.Items,
            Meta = new PageMeta(result.Page, result.PageSize, result.TotalCount, result.TotalPages),
            Links =
            [
                new("/api/v1/ems/employees", "self", "GET"),
                new("/api/v1/ems/employees", "create", "POST"),
            ]
        });
    }

    [HttpGet("lookup")]
    [HasRight("employees.manage")]
    public async Task<IActionResult> Lookup([FromQuery] string? q = null, [FromQuery] int limit = 10, CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new SearchEmployeesQuery(q, limit), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = result,
            Links = [new("/api/v1/ems/employees/lookup", "self", "GET")]
        });
    }

    [HttpGet("{id:guid}")]
    [HasRight("employees.manage")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetEmployeeByIdQuery(id), cancellationToken);
        return Ok(new HateoasResponse<object>
        {
            Data = result,
            Links =
            [
                new($"/api/v1/ems/employees/{id}", "self", "GET"),
                new($"/api/v1/ems/employees/{id}", "update", "PUT"),
            ]
        });
    }

    [HttpPost]
    [HasRight("employees.manage")]
    public async Task<IActionResult> Create([FromBody] CreateEmployeeRequest request, CancellationToken cancellationToken = default)
    {
        var created = await sender.Send(new CreateEmployeeCommand(
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Designation,
            request.Department,
            request.DateOfJoining,
            CurrentUserId()), cancellationToken);

        return Created($"/api/v1/ems/employees/{created.EmployeeId}", new HateoasResponse<object>
        {
            Data = created,
            Links =
            [
                new($"/api/v1/ems/employees/{created.EmployeeId}", "self", "GET"),
                new($"/api/v1/ems/employees/{created.EmployeeId}", "update", "PUT"),
                new("/api/v1/ems/employees", "list", "GET"),
            ]
        });
    }

    [HttpPut("{id:guid}")]
    [HasRight("employees.manage")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeRequest request, CancellationToken cancellationToken = default)
    {
        var updated = await sender.Send(new UpdateEmployeeCommand(
            id,
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Designation,
            request.Department,
            request.DateOfJoining,
            request.IsActive), cancellationToken);

        return Ok(new HateoasResponse<object>
        {
            Data = updated,
            Links =
            [
                new($"/api/v1/ems/employees/{id}", "self", "GET"),
                new("/api/v1/ems/employees", "list", "GET"),
            ]
        });
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public record CreateEmployeeRequest(
        string FullName,
        string? Email,
        string? PhoneNumber,
        string? Designation,
        string? Department,
        DateOnly? DateOfJoining);

    public record UpdateEmployeeRequest(
        string FullName,
        string? Email,
        string? PhoneNumber,
        string? Designation,
        string? Department,
        DateOnly? DateOfJoining,
        bool IsActive);
}
