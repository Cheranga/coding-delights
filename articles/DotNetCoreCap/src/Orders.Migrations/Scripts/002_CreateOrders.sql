CREATE TABLE [orders].[Orders]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [CustomerId] NVARCHAR(256) NOT NULL,
    [Status] VARCHAR(16) NOT NULL,
    [CreatedAtUtc] DATETIMEOFFSET(7) NOT NULL,
    [CompletedAtUtc] DATETIMEOFFSET(7) NULL,
    [RejectionReason] NVARCHAR(512) NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id])
);

CREATE TABLE [orders].[OrderLines]
(
    [OrderId] UNIQUEIDENTIFIER NOT NULL,
    [Sku] NVARCHAR(11) NOT NULL,
    [Quantity] INT NOT NULL,
    CONSTRAINT [PK_OrderLines] PRIMARY KEY ([OrderId], [Sku]),
    CONSTRAINT [FK_OrderLines_Orders] FOREIGN KEY ([OrderId]) REFERENCES [orders].[Orders] ([Id])
);
