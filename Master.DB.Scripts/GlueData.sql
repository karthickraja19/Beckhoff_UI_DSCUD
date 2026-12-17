-- The Data page's Glue and Health tabs in TEAL_Master (Master.Repository GlueDataRepository).
--   [GlueWeighingData]   one row per automatic glue weighing (Glue tab's trend and raw data)
--   [GlueRegressionData] one row per glue calibration (W, B, R2) of a gantry and glue path
--   [GlueHealthData]     one row per gantry each time its cartridge / nozzle figures change,
--                        at most one a minute (Health tab, shown while the PLC is not live)
-- Not to be confused with [HealthData] (machine run / idle / down time) or [MachineHealth].
-- Rows older than App.config RetentionDaysForGlueData (at least 7) are deleted at 23:30 by
-- Master.Scheduler; the newest calibration of each gantry and path is always kept.
-- Safe to run twice: only what is missing is created.
USE [TEAL_Master]
GO

IF OBJECT_ID(N'[dbo].[GlueWeighingData]', N'U') IS NULL
BEGIN
	CREATE TABLE [dbo].[GlueWeighingData](
		[Id] [bigint] IDENTITY(1,1) NOT NULL,
		[WeighingTime] [datetime2](3) NOT NULL,
		[Shift] [nvarchar](50) NOT NULL,
		[Gantry] [nvarchar](50) NOT NULL,
		[Path] [int] NOT NULL,
		[Speed] [float] NOT NULL,           -- dispensing speed, mm/s
		[WeightMg] [float] NOT NULL,
		[NominalMg] [float] NOT NULL,
		[LowerLimitMg] [float] NOT NULL,
		[UpperLimitMg] [float] NOT NULL,
		[Result] [bit] NOT NULL,            -- 1 = within LSL..USL
	 CONSTRAINT [PK_GlueWeighingData] PRIMARY KEY CLUSTERED ([Id] ASC)
	)
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GlueWeighingData_WeighingTime' AND object_id = OBJECT_ID(N'[dbo].[GlueWeighingData]'))
	CREATE NONCLUSTERED INDEX [IX_GlueWeighingData_WeighingTime] ON [dbo].[GlueWeighingData] ([WeighingTime] ASC)
GO

IF OBJECT_ID(N'[dbo].[GlueRegressionData]', N'U') IS NULL
BEGIN
	CREATE TABLE [dbo].[GlueRegressionData](
		[Id] [bigint] IDENTITY(1,1) NOT NULL,
		[CalibratedAt] [datetime2](3) NOT NULL,
		[Gantry] [nvarchar](50) NOT NULL,
		[Path] [int] NOT NULL,
		[W] [float] NOT NULL,
		[B] [float] NOT NULL,
		[R2] [float] NULL,                  -- NULL when the PLC does not report it
	 CONSTRAINT [PK_GlueRegressionData] PRIMARY KEY CLUSTERED ([Id] ASC)
	)
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GlueRegressionData_GantryPath' AND object_id = OBJECT_ID(N'[dbo].[GlueRegressionData]'))
	CREATE NONCLUSTERED INDEX [IX_GlueRegressionData_GantryPath] ON [dbo].[GlueRegressionData] ([Gantry] ASC, [Path] ASC, [CalibratedAt] DESC)
GO

IF OBJECT_ID(N'[dbo].[GlueHealthData]', N'U') IS NULL
BEGIN
	CREATE TABLE [dbo].[GlueHealthData](
		[Id] [bigint] IDENTITY(1,1) NOT NULL,
		[RecordTime] [datetime2](3) NOT NULL,
		[Gantry] [nvarchar](50) NOT NULL,
		[GlueSn] [nvarchar](100) NULL,
		[GlueChangedAt] [datetime2](3) NULL,
		[ProducedQty] [int] NOT NULL,
		[LongPurgeCycles] [int] NOT NULL,
		[ShortPurgeCycles] [int] NOT NULL,
		[WeighingCycles] [int] NOT NULL,
		[RemainingPotLifeHours] [float] NULL,
		[ValveSn] [nvarchar](100) NULL,
		[NozzleId] [nvarchar](100) NULL,
		[NozzleHoursLeft] [float] NULL,     -- NULL when the nozzle hours were not known
		[NozzleLifeHours] [float] NULL,
	 CONSTRAINT [PK_GlueHealthData] PRIMARY KEY CLUSTERED ([Id] ASC)
	)
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_GlueHealthData_GantryTime' AND object_id = OBJECT_ID(N'[dbo].[GlueHealthData]'))
	CREATE NONCLUSTERED INDEX [IX_GlueHealthData_GantryTime] ON [dbo].[GlueHealthData] ([Gantry] ASC, [RecordTime] DESC)
GO
