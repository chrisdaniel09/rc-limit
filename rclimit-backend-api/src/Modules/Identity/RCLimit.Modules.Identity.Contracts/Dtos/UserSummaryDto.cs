namespace RCLimit.Modules.Identity.Contracts.Dtos;

public record UserSummaryDto(
    Guid UserId,
    string? FullName,
    string? Email);
