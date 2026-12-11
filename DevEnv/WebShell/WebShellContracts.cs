namespace DevEnv.Host.WebShell;

internal sealed class WebShellInfoDto
{
    public required string Version { get; init; }
    public required string Theme { get; init; }
    public bool Dark { get; init; }
    public required string Runtime { get; init; }
    public required string WebUi { get; init; }
}

internal sealed class CatalogDto
{
    public List<CatalogGroupDto> Groups { get; init; } = [];
    public int ToolCount { get; init; }
    public required string GeneratedAt { get; init; }
}

internal sealed class CatalogGroupDto
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public List<CatalogCategoryDto> Categories { get; init; } = [];
}

internal sealed class CatalogCategoryDto
{
    public required string Name { get; init; }
    public List<CatalogItemDto> Items { get; init; } = [];
}

internal sealed class CatalogItemDto
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public string Glyph { get; init; } = "";
    public string Color { get; init; } = "#2563EB";

    /// <summary>tool / system / translator / clipboard / route / placeholder。</summary>
    public required string Action { get; init; }

    /// <summary>action=route 时的 SPA 路由。</summary>
    public string? Route { get; init; }
}

internal sealed class OperationDto
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
}
