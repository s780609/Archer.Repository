using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Dynamic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Archer.Extension;
using Archer.Extension.DatabaseHelper;
using Archer.Extension.SecurityHelper;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Archer.Repository
{
    public class Repository : IRepository
    {
        // Update 的 WHERE 條件參數前綴，避免與 SET 的同名參數互相覆蓋
        private const string KeyParameterPrefix = "__key_";

        private readonly string _connectionName;
        private readonly string _connectionString;
        internal readonly DatabaseHelper _databaseHelper;
        internal readonly SecurityHelper _securityHelper;

        public Repository(string connectionString)
        {
            _connectionString = connectionString;
        }

        public Repository(string connectionString, SecurityHelper securityHelper)
        {
            _connectionString = connectionString;
            _securityHelper = securityHelper;
        }

        public Repository(DatabaseHelper databaseHelper, string connectionName)
        {
            _databaseHelper = databaseHelper;
            _connectionName = connectionName;
        }

        /// <summary>
        /// Execute
        /// </summary>
        /// <param name="sql"></param>
        /// <returns></returns>
        public virtual int Execute(string sql, object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return RunInTransaction(isolationLevel, (conn, transaction) => conn.Execute(sql, param, transaction));
        }

        public virtual Task<int> ExecuteAsync(string sql, object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return RunInTransactionAsync(
                isolationLevel,
                (conn, transaction) => conn.ExecuteAsync(new CommandDefinition(sql, param, transaction, cancellationToken: cancellationToken)),
                cancellationToken);
        }

        /// <summary>
        /// Base query. T is generic
        /// </summary>
        /// <typeparam name="Table"></typeparam>
        /// <param name="sql"></param>
        /// <param name="param"></param>
        /// <returns></returns>
        public virtual List<Table> Query<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            string commandText = BuildSelectSql<Table>(sql, param);

            return RunInTransaction(isolationLevel, (conn, transaction) => conn.Query<Table>(commandText, param, transaction).ToList());
        }

        public virtual Task<List<Table>> QueryAsync<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            string commandText = BuildSelectSql<Table>(sql, param);

            return RunInTransactionAsync(
                isolationLevel,
                async (conn, transaction) =>
                {
                    IEnumerable<Table> result = await conn.QueryAsync<Table>(new CommandDefinition(commandText, param, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

                    return result.ToList();
                },
                cancellationToken);
        }

        public virtual Table QuerySingle<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            string commandText = BuildSelectSql<Table>(sql, param);

            return RunInTransaction(isolationLevel, (conn, transaction) => conn.QuerySingle<Table>(commandText, param, transaction));
        }

        public virtual Task<Table> QuerySingleAsync<Table>(string sql = "", object param = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            string commandText = BuildSelectSql<Table>(sql, param);

            return RunInTransactionAsync(
                isolationLevel,
                (conn, transaction) => conn.QuerySingleAsync<Table>(new CommandDefinition(commandText, param, transaction, cancellationToken: cancellationToken)),
                cancellationToken);
        }

        /// <summary>
        /// 幫助產生 where 敘述，會自動產生 [參數]=@參數 的敘述
        /// ex: T tObject = { book= "clean code", bookId= "1" }
        /// string whereSqlScript = GenerateWhereSqlScript{T}(tObject);
        /// whereSqlScript is " WHERE 1=1 AND [book] = @book AND [bookId] = @bookId "
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="tObject"></param>
        /// <returns></returns>
        public virtual string GenerateWhereSqlScript<T>(T tObject)
        {
            return GenerateWhereSqlScript((object)tObject);
        }

        public virtual string GenerateWhereSqlScript(object tObject)
        {
            if (tObject == null)
            {
                throw new ArgumentNullException(nameof(tObject));
            }

            return BuildWhereClause(tObject, string.Empty);
        }

        public virtual string FindTableName<Table>(string regexPattern = "^(.+)$")
        {
            Match match = Regex.Match(typeof(Table).Name, regexPattern);

            return match.Groups[1].Value;
        }

        public virtual int Create<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return this.Create<Table>((object)model, isolationLevel);
        }

        public virtual int Create<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return this.Execute(BuildInsertSql<Table>(model), model, isolationLevel);
        }

        public virtual Task<int> CreateAsync<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return this.CreateAsync<Table>((object)model, isolationLevel, cancellationToken);
        }

        public virtual Task<int> CreateAsync<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return this.ExecuteAsync(BuildInsertSql<Table>(model), model, isolationLevel, cancellationToken);
        }

        /// <summary>
        /// 以 SqlBulkCopy 批次新增（僅支援 SQL Server）
        /// </summary>
        public virtual void Create<Table>(IEnumerable<Table> modelList, SqlBulkCopyOptions sqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity)
        {
            DataTable dataTable = PrepareBulkCopy(modelList);

            using (SqlConnection conn = CreateBulkCopyConnection())
            {
                conn.Open();

                using (SqlTransaction transaction = conn.BeginTransaction())
                using (SqlBulkCopy bulkCopy = CreateBulkCopy<Table>(conn, transaction, sqlBulkCopyOptions, dataTable))
                {
                    bulkCopy.WriteToServer(dataTable);
                    transaction.Commit();
                }
            }
        }

        /// <summary>
        /// 以 SqlBulkCopy 批次新增（僅支援 SQL Server）
        /// </summary>
        public virtual async Task CreateAsync<Table>(IEnumerable<Table> modelList, SqlBulkCopyOptions sqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity, CancellationToken cancellationToken = default)
        {
            DataTable dataTable = PrepareBulkCopy(modelList);

            using (SqlConnection conn = CreateBulkCopyConnection())
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

                using (SqlTransaction transaction = conn.BeginTransaction())
                using (SqlBulkCopy bulkCopy = CreateBulkCopy<Table>(conn, transaction, sqlBulkCopyOptions, dataTable))
                {
                    await bulkCopy.WriteToServerAsync(dataTable, cancellationToken).ConfigureAwait(false);
                    transaction.Commit();
                }
            }
        }

        public virtual int Update<Table>(Table model, Table key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return this.Update<Table>((object)model, (object)key, options, isolationLevel);
        }

        /// <summary>
        /// 更新。key 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免更新整張表）
        /// </summary>
        public virtual int Update<Table>(object model, object key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            string sql = BuildUpdateSql<Table>(model, key, options, out object parameters);

            return this.Execute(sql, parameters, isolationLevel);
        }

        public virtual Task<int> UpdateAsync<Table>(Table model, Table key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return this.UpdateAsync<Table>((object)model, (object)key, options, isolationLevel, cancellationToken);
        }

        /// <summary>
        /// 更新。key 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免更新整張表）
        /// </summary>
        public virtual Task<int> UpdateAsync<Table>(object model, object key, List<RepositoryOption> options = null, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            string sql = BuildUpdateSql<Table>(model, key, options, out object parameters);

            return this.ExecuteAsync(sql, parameters, isolationLevel, cancellationToken);
        }

        public virtual int Delete<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return this.Delete<Table>((object)model, isolationLevel);
        }

        /// <summary>
        /// 刪除。model 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免刪除整張表）
        /// </summary>
        public virtual int Delete<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            return this.Execute(BuildDeleteSql<Table>(model), model, isolationLevel);
        }

        public virtual Task<int> DeleteAsync<Table>(Table model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return this.DeleteAsync<Table>((object)model, isolationLevel, cancellationToken);
        }

        /// <summary>
        /// 刪除。model 至少要有一個非 null 的屬性，否則會丟出 ArgumentException（避免刪除整張表）
        /// </summary>
        public virtual Task<int> DeleteAsync<Table>(object model, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            return this.ExecuteAsync(BuildDeleteSql<Table>(model), model, isolationLevel, cancellationToken);
        }

        public object MergeObjects(object[] objects, List<RepositoryOption> options = null)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>();

            foreach (object obj in objects)
            {
                PropertyInfo[] props = obj.GetType().GetProperties();

                foreach (PropertyInfo prop in props)
                {
                    object value = prop.GetValue(obj);

                    if (value != null || (options != null && options.Contains(RepositoryOption.EnableUpdateNull)))
                    {
                        dict[prop.Name] = value;
                    }
                }
            }

            ExpandoObject mergedObj = new ExpandoObject();
            IDictionary<string, object> mergedObjDict = mergedObj;

            foreach (KeyValuePair<string, object> kvp in dict)
            {
                mergedObjDict[kvp.Key] = kvp.Value;
            }

            return mergedObj;
        }

        /// <summary>
        /// 建立資料庫連線。可覆寫以使用其他連線方式（例如測試用的資料庫）
        /// </summary>
        /// <returns>尚未開啟的連線</returns>
        protected virtual IDbConnection CreateConnection()
        {
            if (_databaseHelper != null)
            {
                return _databaseHelper.CreateConnectionBy(_connectionName);
            }

            string connectionString = _securityHelper != null
                ? _securityHelper.DecryptConn(_connectionString)
                : _connectionString;

            return new SqlConnection(connectionString);
        }

        private T RunInTransaction<T>(IsolationLevel isolationLevel, Func<IDbConnection, IDbTransaction, T> action)
        {
            using (IDbConnection conn = CreateConnection())
            {
                conn.Open();

                // 未 Commit 的交易會在 Dispose 時自動 Rollback
                using (IDbTransaction transaction = conn.BeginTransaction(isolationLevel))
                {
                    T result = action(conn, transaction);
                    transaction.Commit();

                    return result;
                }
            }
        }

        private async Task<T> RunInTransactionAsync<T>(IsolationLevel isolationLevel, Func<IDbConnection, IDbTransaction, Task<T>> action, CancellationToken cancellationToken)
        {
            using (IDbConnection conn = CreateConnection())
            {
                if (conn is DbConnection dbConnection)
                {
                    await dbConnection.OpenAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    conn.Open();
                }

                // 未 Commit 的交易會在 Dispose 時自動 Rollback
                using (IDbTransaction transaction = conn.BeginTransaction(isolationLevel))
                {
                    T result = await action(conn, transaction).ConfigureAwait(false);
                    transaction.Commit();

                    return result;
                }
            }
        }

        private string BuildSelectSql<Table>(string sql, object param)
        {
            if (!string.IsNullOrWhiteSpace(sql))
            {
                return sql;
            }

            string commandText = $" SELECT * FROM {FindTableName<Table>()} ";

            if (param != null)
            {
                commandText += GenerateWhereSqlScript(param);
            }

            return commandText;
        }

        private string BuildInsertSql<Table>(object model)
        {
            model.ThrowIfNull(nameof(model));

            // repository.Create(list) 不指定泛型時，C# 會推斷成 Create<List<T>>(List<T>) 而不是批次新增
            if (model is System.Collections.IEnumerable && !(model is string))
            {
                throw new ArgumentException($"{nameof(model)} is a collection. For bulk insert, specify the element type explicitly: Create<YourModel>(list).", nameof(model));
            }

            string[] propsName = model.GetPropsName();
            string[] propsValue = model.GetPropsValue();
            List<string> columns = new List<string>();

            for (int i = 0; i < propsName.Length; i++)
            {
                if (propsValue[i] != null)
                {
                    columns.Add(propsName[i]);
                }
            }

            if (columns.Count == 0)
            {
                throw new ArgumentException($"{nameof(model)} has no non-null property to insert.", nameof(model));
            }

            string tableName = this.FindTableName<Table>();
            string columnList = string.Join(", ", columns.Select(column => $"[{column}]"));
            string valueList = string.Join(", ", columns.Select(column => $"@{column}"));

            return $" INSERT INTO [dbo].[{tableName}] ( {columnList} ) VALUES ( {valueList} ) ";
        }

        private string BuildUpdateSql<Table>(object model, object key, List<RepositoryOption> options, out object parameters)
        {
            key.ThrowIfNull(nameof(key));
            model.ThrowIfNull(nameof(model));

            bool enableUpdateNull = options != null && options.Contains(RepositoryOption.EnableUpdateNull);
            IDictionary<string, object> parameterMap = new ExpandoObject();
            List<string> setClauses = new List<string>();

            foreach (PropertyInfo prop in GetReadableProperties(model.GetType()))
            {
                object value = prop.GetValue(model);

                if (value != null || enableUpdateNull)
                {
                    setClauses.Add($"[{prop.Name}] = @{prop.Name}");
                    parameterMap[prop.Name] = value;
                }
            }

            if (setClauses.Count == 0)
            {
                throw new ArgumentException($"{nameof(model)} has no property to update. It needs at least one non-null property, or use {nameof(RepositoryOption.EnableUpdateNull)}.", nameof(model));
            }

            foreach (PropertyInfo prop in GetReadableProperties(key.GetType()))
            {
                object value = prop.GetValue(key);

                if (value != null)
                {
                    parameterMap[KeyParameterPrefix + prop.Name] = value;
                }
            }

            if (!HasAnyNonNullProperty(key))
            {
                throw new ArgumentException($"{nameof(key)} has no non-null property, which would update every row. Use {nameof(Execute)} with your own SQL if that is intended.", nameof(key));
            }

            string tableName = this.FindTableName<Table>();

            parameters = parameterMap;

            return $" UPDATE [dbo].[{tableName}] SET {string.Join(", ", setClauses)} {BuildWhereClause(key, KeyParameterPrefix)}";
        }

        private string BuildDeleteSql<Table>(object model)
        {
            model.ThrowIfNull(nameof(model));

            if (!HasAnyNonNullProperty(model))
            {
                throw new ArgumentException($"{nameof(model)} has no non-null property, which would delete every row. Use {nameof(Execute)} with your own SQL if that is intended.", nameof(model));
            }

            string tableName = this.FindTableName<Table>();

            return $" DELETE FROM [dbo].[{tableName}] {this.GenerateWhereSqlScript(model)}";
        }

        private static string BuildWhereClause(object conditions, string parameterPrefix)
        {
            string[] propsName = conditions.GetPropsName();
            string[] propsValue = conditions.GetPropsValue();

            if (propsName.Length != propsValue.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(propsName) + "'s length != " + nameof(propsValue) + "'s length.");
            }

            StringBuilder stringBuilder = new StringBuilder();
            stringBuilder.Append(" WHERE 1=1 ");

            for (int i = 0; i < propsName.Length; i++)
            {
                if (propsValue[i] != null)
                {
                    stringBuilder.Append($" AND [{propsName[i]}] = @{parameterPrefix}{propsName[i]} ");
                }
            }

            return stringBuilder.ToString();
        }

        private static bool HasAnyNonNullProperty(object model)
        {
            return model.GetPropsValue().Any(value => value != null);
        }

        private static PropertyInfo[] GetReadableProperties(Type type)
        {
            return type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(prop => prop.CanRead && prop.GetIndexParameters().Length == 0)
                .ToArray();
        }

        private SqlConnection CreateBulkCopyConnection()
        {
            IDbConnection connection = CreateConnection();

            if (connection is SqlConnection sqlConnection)
            {
                return sqlConnection;
            }

            connection.Dispose();

            throw new NotSupportedException("Bulk insert requires a SQL Server connection.");
        }

        private static DataTable PrepareBulkCopy<Table>(IEnumerable<Table> modelList)
        {
            if (modelList == null)
            {
                throw new ArgumentNullException(nameof(modelList));
            }

            DataTable dataTable = ToDataTable(modelList);

            if (dataTable.Rows.Count == 0)
            {
                throw new ArgumentException("Input model is empty");
            }

            return dataTable;
        }

        private SqlBulkCopy CreateBulkCopy<Table>(SqlConnection conn, SqlTransaction transaction, SqlBulkCopyOptions sqlBulkCopyOptions, DataTable dataTable)
        {
            SqlBulkCopy bulkCopy = new SqlBulkCopy(conn, sqlBulkCopyOptions, transaction)
            {
                DestinationTableName = this.FindTableName<Table>()
            };

            foreach (DataColumn column in dataTable.Columns)
            {
                bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            return bulkCopy;
        }

        /// <summary>
        /// 轉成 DataTable，欄位使用屬性的實際型別（Nullable 取其基礎型別，enum 取其數值型別），null 轉為 DBNull
        /// </summary>
        private static DataTable ToDataTable<T>(IEnumerable<T> items)
        {
            DataTable dataTable = new DataTable(typeof(T).Name);
            PropertyInfo[] props = GetReadableProperties(typeof(T));

            foreach (PropertyInfo prop in props)
            {
                dataTable.Columns.Add(prop.Name, GetColumnType(prop.PropertyType));
            }

            foreach (T item in items)
            {
                object[] values = new object[props.Length];

                for (int i = 0; i < props.Length; i++)
                {
                    values[i] = ToColumnValue(props[i].GetValue(item, null));
                }

                dataTable.Rows.Add(values);
            }

            return dataTable;
        }

        private static Type GetColumnType(Type propertyType)
        {
            Type type = Nullable.GetUnderlyingType(propertyType) ?? propertyType;

            return type.IsEnum ? Enum.GetUnderlyingType(type) : type;
        }

        private static object ToColumnValue(object value)
        {
            if (value == null)
            {
                return DBNull.Value;
            }

            if (value is Enum)
            {
                return Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()));
            }

            return value;
        }
    }
}
