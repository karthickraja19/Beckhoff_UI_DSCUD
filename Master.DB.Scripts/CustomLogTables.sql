-- The tables of the custom logs. The HMI only inserts into them: it never creates or alters a
-- table, so run this by hand. Safe to run again: a table that is there is left as it is.
--
-- The production log has no table here: its rows go to [ProductionData].
--
-- A NEW LOG: copy a block below.
--   * The table's name is CustomLog_ + the log's key in CustomLogs.All (CustomLogs.cs).
--   * Id and LogTime are always needed, as they are here.
--   * Then one column per field of the C# model, with exactly the field's name.
--     bool = bit, short / int = int, uint / long = bigint, float = real, double = float,
--     string = nvarchar(n), n at least the PLC's STRING(n). Allow NULL.
-- A NEW MEMBER in a model:  ALTER TABLE dbo.CustomLog_DryRun ADD [NewMember] int NULL;
--
-- While a table or column is missing the log's rows are not saved here: the running log says why,
-- and they go to the CSV.

USE [TEAL_Master]
GO

IF OBJECT_ID(N'dbo.CustomLog_DryRun', N'U') IS NULL
CREATE TABLE dbo.CustomLog_DryRun (       -- DryRunLogModel
	[Id] bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
	[LogTime] datetime2(3) NOT NULL,
	[S_NO] int NULL,
	[Barcode] nvarchar(100) NULL,
	[Station] nvarchar(100) NULL,
	[CycleTime] float NULL,
	[Result] nvarchar(10) NULL
)
GO

IF OBJECT_ID(N'dbo.CustomLog_StaticDynamic', N'U') IS NULL
CREATE TABLE dbo.CustomLog_StaticDynamic ( -- StaticDynamicLogModel
	[Id] bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
	[LogTime] datetime2(3) NOT NULL,
	[Mode] nvarchar(10) NULL,
	[Ccd] int NULL,
	[Shot] int NULL,
	[Iteration] int NULL,
	[RecipeRow] int NULL,
	[X] float NULL,
	[Y] float NULL,
	[Z] float NULL,
	[A] float NULL,
	[C] float NULL,
	[VisionX] float NULL,
	[VisionY] float NULL,
	[VisionZ] float NULL,
	[Response] nvarchar(250) NULL,
	[Result] nvarchar(24) NULL
)
GO

IF OBJECT_ID(N'dbo.CustomLog_Fun_CNC_ABS', N'U') IS NULL
CREATE TABLE dbo.CustomLog_Fun_CNC_ABS (   -- FUN_AUX_CNC_model
	[Id] bigint IDENTITY(1,1) NOT NULL PRIMARY KEY,
	[LogTime] datetime2(3) NOT NULL,
	[nChannel] int NULL,
	[module] int NULL,
	[Station_name] nvarchar(80) NULL,
	[nAxis] int NULL,
	[rPos] float NULL,
	[rVel] float NULL,
	[rAcc] float NULL,
	[rDec] float NULL
)
GO
