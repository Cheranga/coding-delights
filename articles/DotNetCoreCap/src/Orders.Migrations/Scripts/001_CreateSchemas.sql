IF SCHEMA_ID(N'orders') IS NULL
    EXEC(N'CREATE SCHEMA [orders]');
