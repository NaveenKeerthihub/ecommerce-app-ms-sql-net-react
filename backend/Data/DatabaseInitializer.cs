using System.Data.SqlClient;

namespace backend.Data
{
    public class DatabaseInitializer
    {
        private readonly string _connectionString;

        public DatabaseInitializer(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("UserAppCon")
                ?? throw new InvalidOperationException("Connection string 'UserAppCon' is missing.");
        }

        public void Initialize()
        {
            EnsureDatabaseExists();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            ExecuteNonQuery(connection, @"
IF OBJECT_ID('dbo.ORDER_ITEM', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ORDER_ITEM
    (
        OrderItemID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ORDER_ITEM PRIMARY KEY,
        Quantity INT NOT NULL,
        OrderID INT NOT NULL,
        ProductSizeID INT NOT NULL
    );
END");

            ExecuteNonQuery(connection, @"
IF OBJECT_ID('dbo.[ORDER]', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.[ORDER]
    (
        OrderID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ORDER PRIMARY KEY,
        OrderDateTime DATETIME2 NOT NULL CONSTRAINT DF_ORDER_OrderDateTime DEFAULT SYSUTCDATETIME(),
        TotalPrice DECIMAL(18, 2) NOT NULL,
        OrderStatus NVARCHAR(50) NOT NULL,
        UserID INT NOT NULL
    );
END");

            ExecuteNonQuery(connection, @"
IF OBJECT_ID('dbo.PRODUCT_SIZE', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PRODUCT_SIZE
    (
        ProductSizeID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PRODUCT_SIZE PRIMARY KEY,
        Size INT NOT NULL,
        Price DECIMAL(18, 2) NOT NULL,
        Quantity INT NOT NULL,
        ProductID INT NOT NULL
    );
END");

            ExecuteNonQuery(connection, @"
IF OBJECT_ID('dbo.PRODUCT', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PRODUCT
    (
        ProductID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PRODUCT PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Brand NVARCHAR(50) NOT NULL,
        Description NVARCHAR(1000) NOT NULL,
        ImageURL NVARCHAR(500) NOT NULL
    );
END");

            ExecuteNonQuery(connection, @"
IF OBJECT_ID('dbo.[USER]', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.[USER]
    (
        UserID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_USER PRIMARY KEY,
        FirstName NVARCHAR(100) NOT NULL,
        LastName NVARCHAR(100) NOT NULL,
        Email NVARCHAR(255) NOT NULL,
        Phone NVARCHAR(50) NOT NULL,
        Password NVARCHAR(255) NOT NULL,
        Address NVARCHAR(255) NULL,
        City NVARCHAR(100) NULL,
        PostalCode NVARCHAR(50) NULL,
        CONSTRAINT UQ_USER_Email UNIQUE (Email)
    );
END");

            AddForeignKeyIfMissing(connection, "FK_PRODUCT_SIZE_PRODUCT", "dbo.PRODUCT_SIZE", "ProductID", "dbo.PRODUCT", "ProductID", cascadeDelete: true);
            AddForeignKeyIfMissing(connection, "FK_ORDER_USER", "dbo.[ORDER]", "UserID", "dbo.[USER]", "UserID", cascadeDelete: false);
            AddForeignKeyIfMissing(connection, "FK_ORDER_ITEM_ORDER", "dbo.ORDER_ITEM", "OrderID", "dbo.[ORDER]", "OrderID", cascadeDelete: true);
            AddForeignKeyIfMissing(connection, "FK_ORDER_ITEM_PRODUCT_SIZE", "dbo.ORDER_ITEM", "ProductSizeID", "dbo.PRODUCT_SIZE", "ProductSizeID", cascadeDelete: false);

            SeedData(connection);
        }

        private void EnsureDatabaseExists()
        {
            var builder = new SqlConnectionStringBuilder(_connectionString);
            var databaseName = builder.InitialCatalog;

            if (string.IsNullOrWhiteSpace(databaseName))
            {
                throw new InvalidOperationException("The database name is missing from the connection string.");
            }

            builder.InitialCatalog = "master";
            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = $@"
IF DB_ID(@DatabaseName) IS NULL
BEGIN
    DECLARE @Sql NVARCHAR(MAX) = N'CREATE DATABASE ' + QUOTENAME(@DatabaseName);
    EXEC sp_executesql @Sql;
END";
            command.Parameters.AddWithValue("@DatabaseName", databaseName);
            command.ExecuteNonQuery();
        }

        private static void AddForeignKeyIfMissing(
            SqlConnection connection,
            string constraintName,
            string tableName,
            string columnName,
            string referencedTableName,
            string referencedColumnName,
            bool cascadeDelete)
        {
            var cascadeSql = cascadeDelete ? " ON DELETE CASCADE" : string.Empty;
            ExecuteNonQuery(connection, $@"
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = '{constraintName}')
BEGIN
    ALTER TABLE {tableName}
    ADD CONSTRAINT {constraintName}
    FOREIGN KEY ({columnName}) REFERENCES {referencedTableName}({referencedColumnName}){cascadeSql};
END");
        }

        private static void SeedData(SqlConnection connection)
        {
            ExecuteNonQuery(connection, @"
IF NOT EXISTS (SELECT 1 FROM dbo.[USER])
BEGIN
    INSERT INTO dbo.[USER] (FirstName, LastName, Email, Phone, Password, Address, City, PostalCode)
    VALUES ('Demo', 'Customer', 'demo@example.com', '1234567890', 'password', '123 Store Street', 'Demo City', '10001');
END");

            ExecuteNonQuery(connection, @"
IF NOT EXISTS (SELECT 1 FROM dbo.PRODUCT)
BEGIN
    INSERT INTO dbo.PRODUCT (Name, Brand, Description, ImageURL)
    VALUES
    ('Air Max 90', 'Nike', 'Classic running-inspired sneaker with everyday cushioning.', 'https://images.unsplash.com/photo-1542291026-7eec264c27ff?auto=format&fit=crop&w=900&q=80'),
    ('Chuck Taylor All Star', 'Converse', 'Canvas high-top sneaker with a timeless streetwear profile.', 'https://images.unsplash.com/photo-1607522370275-f14206abe5d3?auto=format&fit=crop&w=900&q=80'),
    ('Ultraboost', 'Adidas', 'Comfortable knit sneaker built for daily miles and casual wear.', 'https://images.unsplash.com/photo-1608231387042-66d1773070a5?auto=format&fit=crop&w=900&q=80');

    INSERT INTO dbo.PRODUCT_SIZE (Size, Price, Quantity, ProductID)
    SELECT SizeValue, PriceValue, QuantityValue, ProductID
    FROM dbo.PRODUCT
    CROSS APPLY (VALUES
        (40, CAST(899.00 AS DECIMAL(18,2)), 10),
        (41, CAST(899.00 AS DECIMAL(18,2)), 8),
        (42, CAST(949.00 AS DECIMAL(18,2)), 12)
    ) AS ProductSizes(SizeValue, PriceValue, QuantityValue);
END");
        }

        private static void ExecuteNonQuery(SqlConnection connection, string sql)
        {
            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }
    }
}
