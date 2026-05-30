-- ============================================================
-- Database: DBHookParing
-- Project : PDU - Baseplate Log Monitor
-- Created : 2026
-- ============================================================

USE [DBHookParing]
GO

-- ============================================================
-- Table: BaseplateWeightLog
-- ============================================================
IF NOT EXISTS (
    SELECT 1 FROM sys.tables WHERE name = 'BaseplateWeightLog' AND type = 'U'
)
BEGIN
    CREATE TABLE [dbo].[BaseplateWeightLog] (
        [ID]            BIGINT IDENTITY(1,1) NOT NULL,
        [LogDate]       DATE           NOT NULL,
        [LogTime]       TIME(0)        NOT NULL,
        [CalMP1]        INT            NULL,
        [CalMP4]        INT            NULL,
        [UserCode]      NVARCHAR(20)   NULL,
        [SeriesNo]      NVARCHAR(50)   NOT NULL,
        [DiffMP1to4]    DECIMAL(10,3)  NULL,
        [MP1]           DECIMAL(10,3)  NULL,
        [MP4]           DECIMAL(10,3)  NULL,
        [SourceFile]    NVARCHAR(260)  NULL,
        [InsertedAt]    DATETIME2(0)   NOT NULL CONSTRAINT DF_BaseplateWeightLog_InsertedAt DEFAULT GETDATE(),

        CONSTRAINT PK_BaseplateWeightLog PRIMARY KEY CLUSTERED ([ID] ASC)
    );

    -- Unique constraint for duplicate detection
    CREATE UNIQUE NONCLUSTERED INDEX UX_BaseplateWeightLog_Key
        ON [dbo].[BaseplateWeightLog] ([LogDate], [LogTime], [SeriesNo]);

    -- Index for dashboard queries (date range)
    CREATE NONCLUSTERED INDEX IX_BaseplateWeightLog_Date
        ON [dbo].[BaseplateWeightLog] ([LogDate] DESC, [LogTime] DESC);

    PRINT 'Table [BaseplateWeightLog] created successfully.';
END
ELSE
BEGIN
    PRINT 'Table [BaseplateWeightLog] already exists — skipped.';
END
GO
