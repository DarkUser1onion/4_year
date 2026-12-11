namespace GentooBuildFarm.Controllers;

public record PackageDto(int Id, string Name, string Category, string Version,
    string? Description, string? Homepage);
public record PackageV2Dto(int Id, string Name, string Category, string Version,
    string? Description, double BuildSuccessRate);
public record CreatePackageRequest(string Name, string Category, string Version,
    string? Description, string? Homepage);
public record LoginRequest(string Email, string Password);
public record CreateBuildRequest(int PackageId, string Priority = "Normal");
