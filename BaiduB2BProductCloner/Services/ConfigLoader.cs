using BaiduB2BProductCloner.Models;

namespace BaiduB2BProductCloner.Services;

public static class ConfigLoader
{
    private const string DatabaseConnectionEnvironmentVariable = "DEPLOYDB_CONN";

    public static AppOptions Load()
    {
        var connectionString = Environment.GetEnvironmentVariable(DatabaseConnectionEnvironmentVariable) ?? "";

        return new AppOptions
        {
            ConnectionString = connectionString
        };
    }
}
