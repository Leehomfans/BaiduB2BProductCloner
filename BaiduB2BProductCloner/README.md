# 百度爱采购后台产品同步入库

WinForms 桌面工具，启动后内嵌 WebView2 浏览器并自动打开：

```text
https://b2bwork.baidu.com/
```

用户在内嵌浏览器里登录百度爱采购后台后，程序会读取当前登录态 Cookie，调用百度后台接口拉取在线产品列表和产品详情，再写入 SQL Server 表：

```text
dbo.BaiduACG_CloneProductInfo
```

## 使用流程

1. 运行程序。
2. 在内嵌浏览器里登录 `b2bwork.baidu.com`。
3. 填写搜了网账号。
4. 点击“同步入库”。

公司名、MemberId 和 token 会通过 `getUserInfo` 自动读取；数据库连接字符串只从环境变量 `DEPLOYDB_CONN` 读取。

## 配置

`appsettings.json` 示例：

```json
{
  "StartUrl": "https://b2bwork.baidu.com/",
  "RequestTimeoutSeconds": 60
}
```

数据库连接字符串从环境变量 `DEPLOYDB_CONN` 读取，例如：
```powershell
$env:DEPLOYDB_CONN = "Server=.;Database=YourDb;User ID=sa;Password=your_password;TrustServerCertificate=True;"
```

## 同步逻辑

列表接口：

```text
https://b2bwork.baidu.com/api/goods/getList?type=online&p={page}&s=100
```

详情接口：

```text
https://b2bwork.baidu.com/api/goods/getdetail?id={id}&oriStatus=60
```

入库前会先查：

```sql
select accountid from account where accountname = @accountname
```

然后按 `AccountId + ProductName + MemberId` 判断是否已存在；不存在才插入：

```text
AccountId, ProductName, ProductUrl, ShopName, MemberId, NeedPublish, OnSale, JsonResult
```

`JsonResult` 按你给的 `parseJson` 结构生成，包含价格、图片、视频、分类、规格参数、详情、保障、店铺和 SPU 信息。

## 构建

```powershell
dotnet build BaiduB2BProductCloner\BaiduB2BProductCloner.csproj
```
