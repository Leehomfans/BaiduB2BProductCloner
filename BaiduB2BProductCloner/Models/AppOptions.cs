namespace BaiduB2BProductCloner.Models;

public sealed record AppOptions
{
    public string StartUrl { get; init; } = "https://b2bwork.baidu.com/";
    public string ConnectionString { get; init; } = "";
    public int RequestTimeoutSeconds { get; init; } = 60;
}
