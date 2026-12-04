CREATE DATABASE TEAL_Master;
USE [TEAL_Master]
GO

SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE TABLE [dbo].[HealthData](
	[Date] [date] NOT NULL,
	[Shift] [varchar](20) NOT NULL,
	[HealthCategory] [varchar](50) NOT NULL,
	[StartTime] [datetime] NOT NULL,
	[EndTime] [datetime] NOT NULL,
	[TotalTime] [float] NOT NULL
) ON [PRIMARY]
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE TABLE [dbo].[OEEData](
	[DateTime] [datetime] NOT NULL,
	[Availability] [float] NOT NULL,
	[Performance] [float] NOT NULL,
	[Quality] [float] NOT NULL
) ON [PRIMARY]
GO


SET QUOTED_IDENTIFIER ON
GO

CREATE TABLE [dbo].[ProductionData](
	[Date] [date] NOT NULL,
	[Shift] [varchar](20) NOT NULL,
	[ProductionTime] [datetime] NOT NULL,
	[ProductCode] [varchar](max) NOT NULL,
	[ProductionStatus] [bit] NOT NULL,
	[CycleTime] [float] NULL,
	[Iteration] [int] NOT NULL,
	[Tossing] [bit] NOT NULL
) ON [PRIMARY] TEXTIMAGE_ON [PRIMARY]
GO

ALTER TABLE [dbo].[ProductionData] ADD  DEFAULT ((0)) FOR [ProductionStatus]
GO

ALTER TABLE [dbo].[ProductionData] ADD  DEFAULT ((0)) FOR [Iteration]
GO

ALTER TABLE [dbo].[ProductionData] ADD  DEFAULT ((0)) FOR [Tossing]
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE TABLE [dbo].[ProductionDataHourly](
	[Date] [date] NOT NULL,
	[Shift] [varchar](20) NOT NULL,
	[Hour] [int] NOT NULL,
	[ProductCount] [int] NULL
) ON [PRIMARY]
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE TABLE [dbo].[ShiftData](
	[Date] [date] NOT NULL,
	[Shift] [varchar](1) NOT NULL,
	[RunTime] [float] NULL,
	[DownTime] [float] NULL,
	[IdleTime] [float] NULL,
	[PlannedDownTime] [float] NULL,
	[BreakTime] [float] NULL,
	[PassCount] [int] NULL,
	[FailCount] [int] NULL,
	[Yield] [float] NULL,
	[OEE] [float] NULL,
	[MTBF] [float] NULL,
	[MTBA] [float] NULL,
	[TossingRate] [float] NULL,
	[RetestRate] [float] NULL,
	[LastUpdated] [datetime] NULL
) ON [PRIMARY]
GO

SET QUOTED_IDENTIFIER ON
GO
CREATE TABLE [dbo].[Alarms](
	[ID] [int] IDENTITY(1,1) NOT NULL,
	[AlarmCode] [varchar](50) NULL,
	[AlarmDescription] [varchar](max) NULL,
	[AlarmType] [varchar](1000) NULL,
	[Shift] [varchar](50) NULL,
	[StartTime] [datetime] NULL,
	[EndTime] [datetime] NULL) ON [PRIMARY]
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE TABLE [dbo].[Shift](
	[Shift] [varchar](15) NULL,
	[StartTime] [time](0) NULL,
	[EndTime] [time](0) NULL
) ON [PRIMARY]
GO
GO
INSERT [dbo].[Shift] ([Shift], [StartTime], [EndTime]) VALUES (N'A', CAST(N'06:00:00' AS Time), CAST(N'14:00:00' AS Time))
INSERT [dbo].[Shift] ([Shift], [StartTime], [EndTime]) VALUES (N'B', CAST(N'14:00:00' AS Time), CAST(N'22:00:00' AS Time))
INSERT [dbo].[Shift] ([Shift], [StartTime], [EndTime]) VALUES (N'C', CAST(N'22:00:00' AS Time), CAST(N'06:00:00' AS Time))
GO