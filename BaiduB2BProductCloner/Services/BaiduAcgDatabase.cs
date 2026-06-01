using BaiduB2BProductCloner.Models;
using Microsoft.Data.SqlClient;

namespace BaiduB2BProductCloner.Services;

public sealed class BaiduAcgDatabase
{
    private readonly string _connectionString;

    public BaiduAcgDatabase(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            TrustServerCertificate = true
        };
        _connectionString = builder.ConnectionString;
    }

    public async Task<int> GetAccountIdAsync(string accountName, CancellationToken cancellationToken)
    {
        const string sql = "select accountid from account where accountname = @accountname";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@accountname", accountName);

        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
    }

    public async Task<bool> InsertIfNotExistsAsync(
        int accountId,
        string shopName,
        int memberId,
        BaiduAcgCloneProduct product,
        CancellationToken cancellationToken)
    {
        const string sql = """
            if not exists (
                select 1
                from dbo.BaiduACG_CloneProductInfo
                where AccountId = @AccountId
                  and ProductName = @ProductName
                  and MemberId = @MemberId
            )
            begin
                insert into dbo.BaiduACG_CloneProductInfo
                (
                    AccountId,
                    ProductName,
                    ProductUrl,
                    ShopName,
                    MemberId,
                    NeedPublish,
                    OnSale,
                    JsonResult
                )
                values
                (
                    @AccountId,
                    @ProductName,
                    @ProductUrl,
                    @ShopName,
                    @MemberId,
                    0,
                    1,
                    @JsonResult
                );
            end
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@AccountId", accountId);
        command.Parameters.AddWithValue("@ProductName", product.ProductName);
        command.Parameters.AddWithValue("@ProductUrl", product.ProductUrl);
        command.Parameters.AddWithValue("@ShopName", shopName);
        command.Parameters.AddWithValue("@MemberId", memberId);
        command.Parameters.AddWithValue("@JsonResult", product.JsonResult);

        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
