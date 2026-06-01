using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using BaiduB2BProductCloner.Models;
using Microsoft.Web.WebView2.WinForms;

namespace BaiduB2BProductCloner.Services;

public sealed class BaiduAcgSyncService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    public async Task<BaiduAcgUserInfo> GetUserInfoAsync(WebView2 browser, CancellationToken cancellationToken)
    {
        var cookieHeader = await GetCookieHeaderAsync(browser);
        if (string.IsNullOrWhiteSpace(cookieHeader))
        {
            throw new InvalidOperationException("没有读取到 b2bwork.baidu.com 的登录 Cookie，请先在内嵌浏览器完成登录。");
        }

        using var httpClient = CreateHttpClient(cookieHeader);
        var userInfoJson = await httpClient.GetStringAsync(BuildUserInfoUrl(), cancellationToken);
        var root = JsonNode.Parse(userInfoJson)?.AsObject();

        if (root?["status"]?.GetValue<int>() != 0)
        {
            throw new InvalidOperationException("getUserInfo 返回异常，无法读取登录企业信息。");
        }

        var data = root["data"]?.AsObject();
        var isLogin = data?["isLogin"]?.GetValue<int>() == 1;
        if (!isLogin)
        {
            throw new InvalidOperationException("当前百度爱采购后台未登录，请先完成登录。");
        }

        return new BaiduAcgUserInfo
        {
            IsLogin = true,
            MemberId = data?["acctId"]?.GetValue<int>() ?? data?["userKey"]?.GetValue<int>() ?? 0,
            EnterpriseName = GetString(data, "enterpriseName") ?? GetString(data, "nickName") ?? "",
            Token = GetString(root["inf"]?.AsObject(), "csrf_token") ?? ""
        };
    }

    public async Task<BaiduAcgSyncResult> SyncAsync(
        WebView2 browser,
        string accountName,
        string shopName,
        int memberId,
        string token,
        string connectionString,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(shopName) || memberId <= 0)
        {
            var userInfo = await GetUserInfoAsync(browser, cancellationToken);
            shopName = string.IsNullOrWhiteSpace(shopName) ? userInfo.EnterpriseName : shopName;
            memberId = memberId <= 0 ? userInfo.MemberId : memberId;
            token = string.IsNullOrWhiteSpace(token) ? userInfo.Token : token;
            log($"已读取登录信息：{shopName}，MemberId={memberId}");
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            token = await TryGetTokenAsync(browser);
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("没有获取到 token。getUserInfo 未返回 csrf_token，请从后台接口 URL 中复制 token 填入。");
        }

        if (string.IsNullOrWhiteSpace(shopName) || memberId <= 0)
        {
            throw new InvalidOperationException("没有获取到公司名或 MemberId，请确认 getUserInfo 返回 enterpriseName 和 acctId。");
        }

        var database = new BaiduAcgDatabase(connectionString);
        var accountId = await database.GetAccountIdAsync(accountName, cancellationToken);
        if (accountId <= 0)
        {
            throw new InvalidOperationException($"数据库 account 表里没有找到账号：{accountName}");
        }

        var cookieHeader = await GetCookieHeaderAsync(browser);
        using var httpClient = CreateHttpClient(cookieHeader);
        var totalFromBaidu = 0;
        var detailCount = 0;
        var insertedCount = 0;
        var skippedCount = 0;
        var pageCount = 1;

        for (var page = 1; page <= pageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var listJson = await httpClient.GetStringAsync(BuildListUrl(token, page), cancellationToken);
            var root = JsonNode.Parse(listJson)?.AsObject();
            if (root?["status"]?.GetValue<int>() != 0)
            {
                log($"第 {page} 页返回异常，停止同步。");
                break;
            }

            var data = root["data"]?.AsObject();
            if (page == 1)
            {
                totalFromBaidu = data?["total"]?.GetValue<int>() ?? 0;
                pageCount = Math.Max(1, (int)Math.Ceiling(totalFromBaidu / 100d));
                log($"百度后台在线产品共 {totalFromBaidu} 条，预计 {pageCount} 页。");
            }

            var list = data?["list"]?.AsArray();
            if (list is null || list.Count == 0)
            {
                log($"第 {page} 页没有产品，停止同步。");
                break;
            }

            log($"开始处理第 {page}/{pageCount} 页，{list.Count} 条。");

            foreach (var listItem in list.OfType<JsonObject>())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var id = GetString(listItem, "id");
                var name = GetString(listItem, "name");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                {
                    skippedCount++;
                    continue;
                }

                var detailJson = await httpClient.GetStringAsync(BuildDetailUrl(token, id), cancellationToken);
                var jsonResult = BaiduAcgJsonParser.ParseDetailJson(detailJson);
                if (string.IsNullOrWhiteSpace(jsonResult))
                {
                    skippedCount++;
                    log($"跳过产品：{name}，详情 JSON 缺少 data.item。");
                    continue;
                }

                detailCount++;
                var product = new BaiduAcgCloneProduct
                {
                    ProductName = name,
                    ProductUrl = GetString(listItem, "pc_url") ?? "",
                    JsonResult = jsonResult
                };

                var inserted = await database.InsertIfNotExistsAsync(
                    accountId,
                    shopName,
                    memberId,
                    product,
                    cancellationToken);

                if (inserted)
                {
                    insertedCount++;
                    log($"成功：{name}");
                }
                else
                {
                    skippedCount++;
                    log($"已存在：{name}");
                }
            }
        }

        return new BaiduAcgSyncResult
        {
            TotalFromBaidu = totalFromBaidu,
            DetailCount = detailCount,
            InsertedCount = insertedCount,
            SkippedCount = skippedCount
        };
    }

    private static HttpClient CreateHttpClient(string cookieHeader)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All
        };

        var httpClient = new HttpClient(handler);
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-cn");
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookieHeader);
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/135.0.0.0 Safari/537.36");
        return httpClient;
    }

    private static async Task<string> GetCookieHeaderAsync(WebView2 browser)
    {
        var cookies = await browser.CoreWebView2.CookieManager.GetCookiesAsync("https://b2bwork.baidu.com/");
        return string.Join("; ", cookies.Select(cookie => $"{cookie.Name}={cookie.Value}"));
    }

    private static async Task<string> TryGetTokenAsync(WebView2 browser)
    {
        const string script = """
            (() => {
              const fromUrl = new URLSearchParams(location.search).get('token');
              if (fromUrl) return fromUrl;
              const stores = [localStorage, sessionStorage];
              for (const store of stores) {
                for (let i = 0; i < store.length; i++) {
                  const key = store.key(i);
                  if (!key || !/token|csrf/i.test(key)) continue;
                  const value = store.getItem(key);
                  if (value && value.length > 8) return value;
                }
              }
              return '';
            })();
            """;

        var raw = await browser.ExecuteScriptAsync(script);
        return JsonSerializer.Deserialize<string>(raw, JsonOptions) ?? "";
    }

    private static string BuildUserInfoUrl()
    {
        return "https://b2bwork.baidu.com/api/auth/getUserInfo" +
            $"?froms=zz&ucid=&timeStamp={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" +
            $"&requestId={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}{Random.Shared.Next(1000, 9999)}";
    }

    private static string BuildListUrl(string token, int page)
    {
        return "https://b2bwork.baidu.com/api/goods/getList" +
            $"?token={Uri.EscapeDataString(token)}" +
            $"&froms=zz&ucid=&timeStamp={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" +
            $"&type=online&p={page}&s=100&q=&convertTrade=0&isComplete=&isJyb=0&isJyt=0&sortby=addTime&order=desc";
    }

    private static string BuildDetailUrl(string token, string id)
    {
        return "https://b2bwork.baidu.com/api/goods/getdetail" +
            $"?token={Uri.EscapeDataString(token)}" +
            $"&froms=zz&ucid=&timeStamp={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" +
            $"&requestId={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}{Random.Shared.Next(1000, 9999)}" +
            $"&id={Uri.EscapeDataString(id)}&oriStatus=60";
    }

    private static string? GetString(JsonObject? obj, string name)
    {
        if (obj is null || !obj.TryGetPropertyValue(name, out var value) || value is null)
        {
            return null;
        }

        return value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text)
            ? text
            : value.ToString();
    }
}
