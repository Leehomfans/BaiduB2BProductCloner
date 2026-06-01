using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace BaiduB2BProductCloner.Services;

public static class BaiduAcgJsonParser
{
    private static readonly JsonSerializerOptions WriteOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    public static string ParseDetailJson(string originJson)
    {
        var root = JsonNode.Parse(originJson)?.AsObject();
        var item = root?["data"]?["item"]?.AsObject();
        if (item is null)
        {
            return "";
        }

        var priceList = new JsonArray();
        if (item["priceSpecification"] is JsonArray priceSpecification)
        {
            foreach (var p in priceSpecification.OfType<JsonObject>())
            {
                var rawPrice = GetString(p, "price");
                var price = decimal.TryParse(rawPrice, out var value) ? value : 0m;
                priceList.Add(new JsonObject
                {
                    ["price"] = price.ToString("0.00"),
                    ["priceCurrency"] = "yuan",
                    ["minValue"] = GetString(p, "minValue"),
                    ["maxValue"] = GetString(p, "maxValue"),
                    ["unitCode"] = GetString(item, "unit")
                });
            }
        }

        var picList = new JsonArray();
        if (item["canonicalImage"] is JsonArray canonicalImage)
        {
            foreach (var image in canonicalImage.OfType<JsonObject>())
            {
                var url = GetString(image, "url");
                if (!string.IsNullOrWhiteSpace(url))
                {
                    picList.Add(url);
                }
            }
        }

        var videoList = new JsonArray();
        if (item["canonicalVideo"] is JsonArray canonicalVideo)
        {
            foreach (var video in canonicalVideo.OfType<JsonObject>())
            {
                videoList.Add(new JsonObject
                {
                    ["video_id"] = GetString(video, "id"),
                    ["src"] = GetString(video, "url"),
                    ["poster"] = GetString(video, "thumbUrl")
                });
            }
        }

        var category = "";
        if (root?["data"]?["categories"] is JsonArray categories)
        {
            category = string.Join(";", categories
                .OfType<JsonObject>()
                .Select(categoryNode => GetString(categoryNode, "name"))
                .Where(name => !string.IsNullOrWhiteSpace(name)));
        }

        var meta = new JsonArray();
        if (item["meta"] is JsonArray metaArray)
        {
            foreach (var m in metaArray.OfType<JsonObject>())
            {
                meta.Add(new JsonObject
                {
                    ["k"] = GetString(m, "k"),
                    ["v"] = GetString(m, "v")
                });
            }
        }

        var tags = "";
        if (item["tag"] is JsonArray tagArray)
        {
            tags = string.Join(";", tagArray.Select(tag => tag?.ToString()).Where(tag => !string.IsNullOrWhiteSpace(tag)));
        }

        var foundingLocation = item["foundingLocation"]?.AsObject();
        var result = new JsonObject
        {
            ["item"] = new JsonObject
            {
                ["id"] = GetString(item, "id"),
                ["fullName"] = GetString(item, "name"),
                ["xzhid"] = GetString(item, "shopId"),
                ["dedup_id"] = GetString(item, "spuId"),
                ["priceList"] = priceList,
                ["picUrl"] = picList.FirstOrDefault()?.ToString(),
                ["picList"] = picList,
                ["videoList"] = videoList,
                ["fhLocation"] = $"{GetString(foundingLocation, "v1")} {GetString(foundingLocation, "v2")}".Trim(),
                ["category"] = category,
                ["brandName"] = GetString(item["brand"]?.AsObject(), "name"),
                ["url"] = GetString(item, "loc"),
                ["detail_v2"] = GetString(item, "itemDescription"),
                ["meta"] = meta,
                ["prodTag"] = tags,
                ["buyerProtection"] = item["buyerProtection"]?.DeepClone(),
                ["shopId"] = item["shopId"]?.DeepClone(),
                ["spuId"] = item["spuId"]?.DeepClone(),
                ["online_trade_score"] = item["online_trade_score"]?.DeepClone(),
                ["star"] = item["star"]?.DeepClone()
            }
        };

        return result.ToJsonString(WriteOptions);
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
