# Archer.Repository
用來幫忙產生並執行`SQL script`於SQL Server的套件    

## API
|  名稱   | 說明   | 泛型 |  參數 |
|  ----  | ----  | ---- | ---- |
| Execute  | 執行SQL  | Table  | sql, param, `Isolation Level`  |
| Query  | 查詢  | Table  | sql, param, `Isolation Level`  |
| QuerySingle  | 單一查詢  | Table  | sql, param, options, `Isolation Level`  |
| Create  | 新增  | Table  | model, `Isolation Level` |
| Update  | 更新 | Table  | model, key, `Isolation Level`  |
| Delete  | 刪除  | Table  | model, `Isolation Level`  |

📌 上面方法 `Isolation Level` 預設為 `ReadCommitted`

📌 每個方法都有對應的非同步版本（`ExecuteAsync`、`QueryAsync`、`QuerySingleAsync`、`CreateAsync`、`UpdateAsync`、`DeleteAsync`），最後一個參數可傳入 `CancellationToken`

📌 `Update` 的 key 與 `Delete` 的 model 至少要有一個非 null 的屬性，否則會丟出 `ArgumentException`，避免不小心更新或刪除整張表。確定要整張表操作時請用 `Execute` 自己寫 SQL

## 2.0.0 變更
- `IRepository` 新增非同步方法；自行實作 `IRepository` 的類別需要補上這些方法
- `Update` / `Delete` 條件全為 null 時改為丟出 `ArgumentException`（原本會產生 `WHERE 1=1`，影響整張表）
- `Update` 的 key 與 model 有同名屬性時（例如要修改當作條件的欄位本身），原本參數會互相覆蓋，現在可正確更新
- 批次新增（`Create<T>(IEnumerable<T>)`）
  - 使用 `DatabaseHelper` 建構子時也能正常連線
  - 欄位改用屬性的實際型別，`DateTime`、`byte[]`、`enum` 可正確寫入
  - 未指定泛型直接呼叫 `Create(list)` 時，C# 會選到單筆新增的多載。現在會丟出清楚的 `ArgumentException`，請改用 `Create<YourModel>(list)`
- `GenerateWhereSqlScript` 產生的欄位名稱加上中括號（`[Group] = @Group`），保留字欄位也能查詢
- 新增 `protected virtual IDbConnection CreateConnection()`，可覆寫以改用其他連線（例如測試用資料庫）
- 例外不再輸出到 Console，直接往外拋出

## 用法範例
引入並建立連線
```C#
using Archer.Repository

Repository repository = new Repository("your connection string", securityHelper);
```

根據要查詢的table，建立model class，並且記得都要預設為 null
```C#
public class Users
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    public string? Account { get; set; }
}
```

查詢
```C#
var loans = repository.Query<Loan>();

var groupCodes = repository.Query<GroupCodes>("SELECT * FROM GroupCode;");

var users = repository.Query<Users>(param: new { Account = "123456" });
```

新增
```C#
repository.Create(new Users
{
   Name = "測試CREATE",
   Account = "t1123456",
});
```

更新
```C#
repository.Update<Users>(new
{
    Group = 2,
},
new
{
    Name = "測試CREATE",
    Account = "t1123456",
});
```

刪除
```C# 
repository.Delete<Users>(new
{
    Name = "測試CREATE",
    Account = "t1123456",
});
```

批次新增（僅支援 SQL Server，請明確指定泛型）
```C#
repository.Create<Users>(usersList);
```

非同步
```C#
List<Users> users = await repository.QueryAsync<Users>(param: new { Account = "123456" }, cancellationToken: cancellationToken);

await repository.UpdateAsync<Users>(new { Group = 2 }, new { Account = "t1123456" });
```