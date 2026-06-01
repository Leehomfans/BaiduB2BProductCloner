namespace BaiduB2BProductCloner.Models;

public sealed record BaiduAcgCloneProduct
{
    public required string ProductName { get; init; }
    public string ProductUrl { get; init; } = "";
    public required string JsonResult { get; init; }
}

public sealed record BaiduAcgSyncResult
{
    public int TotalFromBaidu { get; init; }
    public int DetailCount { get; init; }
    public int InsertedCount { get; init; }
    public int SkippedCount { get; init; }
}

public sealed record BaiduAcgUserInfo
{
    public int MemberId { get; init; }
    public string EnterpriseName { get; init; } = "";
    public string Token { get; init; } = "";
    public bool IsLogin { get; init; }
}
