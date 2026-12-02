using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace Archer.Repository
{
    public interface IRepository
    {
        /// <summary>
        /// Execute
        /// </summary>
        /// <param name="sql"></param>
        /// <returns></returns>
        int Execute(string sql, object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<int> ExecuteAsync(string sql, object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        /// <summary>
        /// Base query. T is generic
        /// </summary>
        /// <typeparam name="Table"></typeparam>
        /// <param name="sql"></param>
        /// <param name="param"></param>
        /// <returns></returns>
        List<Table> Query<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<List<Table>> QueryAsync<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        Table QuerySingle<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<Table> QuerySingleAsync<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        /// <summary>
        /// 幫助產生 where 敘述，會自動產生 [參數=@參數] 的敘述
        /// <br></br>
        /// ex: T tObject = { book= "clean code", bookId= "1" }
        /// <br></br>
        /// string whereSqlScript = GenerateWhereSqlScript{T}(tObject);
        /// <br></br>
        /// Then, 
        /// whereSqlScript's value is " WHERE 1=1 AND [book] = @book AND [bookId] = @bookId "
        /// </summary>
        /// <typeparam name="Table"></typeparam>
        /// <param name="tObject"></param>
        /// <returns></returns>
        string GenerateWhereSqlScript<Table>(Table tObject);

        string GenerateWhereSqlScript(object tObject);

        string FindTableName<Table>(string regexPattern = "^(.+)$");

        int Create<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        int Create<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<int> CreateAsync<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        Task<int> CreateAsync<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        /// <summary>
        /// 以 SqlBulkCopy 批次新增（僅支援 SQL Server）
        /// </summary>
        void Create<Table>(IEnumerable<Table> modelList, SqlBulkCopyOptions sqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity);

        /// <summary>
        /// 以 SqlBulkCopy 批次新增（僅支援 SQL Server）
        /// </summary>
        Task CreateAsync<Table>(IEnumerable<Table> modelList, SqlBulkCopyOptions sqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity, CancellationToken cancellationToken = default);

        /// <summary>
        /// 更新。key 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免更新整張表）
        /// </summary>
        int Update<Table>(Table model, Table key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        /// <summary>
        /// 更新。key 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免更新整張表）
        /// </summary>
        int Update<Table>(object model, object key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<int> UpdateAsync<Table>(Table model, Table key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        Task<int> UpdateAsync<Table>(object model, object key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        /// <summary>
        /// 刪除。model 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免刪除整張表）
        /// </summary>
        int Delete<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        /// <summary>
        /// 刪除。model 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免刪除整張表）
        /// </summary>
        int Delete<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted);

        Task<int> DeleteAsync<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

        Task<int> DeleteAsync<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);
    }
}
