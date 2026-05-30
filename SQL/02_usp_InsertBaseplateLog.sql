-- ============================================================
-- Stored Procedure: usp_InsertBaseplateLog
-- Purpose        : Insert a single Baseplate weight log row.
--                  Silently skips if (LogDate + LogTime + SeriesNo) already exists.
-- Called by      : C# BaseplateLogMonitor application
-- ============================================================

USE [DBHookParing]
GO

IF OBJECT_ID('dbo.usp_InsertBaseplateLog', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_InsertBaseplateLog];
GO

CREATE PROCEDURE [dbo].[usp_InsertBaseplateLog]
    @LogDate        DATE,
    @LogTime        TIME(0),
    @CalMP1         INT,
    @CalMP4         INT,
    @UserCode       NVARCHAR(20),
    @SeriesNo       NVARCHAR(50),
    @DiffMP1to4     DECIMAL(10,3),
    @MP1            DECIMAL(10,3),
    @MP4            DECIMAL(10,3),
    @SourceFile     NVARCHAR(260),
    @IsNew          BIT OUTPUT          -- 1 = inserted, 0 = duplicate skipped
AS
BEGIN
    SET NOCOUNT ON;

    -- Check for existing record (Date + Time + SeriesNo)
    IF EXISTS (
        SELECT 1
        FROM [dbo].[BaseplateWeightLog]
        WHERE [LogDate]  = @LogDate
          AND [LogTime]  = @LogTime
          AND [SeriesNo] = @SeriesNo
    )
    BEGIN
        SET @IsNew = 0;
        RETURN;
    END

    -- Insert new record
    INSERT INTO [dbo].[BaseplateWeightLog]
        ([LogDate], [LogTime], [CalMP1], [CalMP4], [UserCode],
         [SeriesNo], [DiffMP1to4], [MP1], [MP4], [SourceFile])
    VALUES
        (@LogDate, @LogTime, @CalMP1, @CalMP4, @UserCode,
         @SeriesNo, @DiffMP1to4, @MP1, @MP4, @SourceFile);

    SET @IsNew = 1;
END
GO

PRINT 'Stored Procedure [usp_InsertBaseplateLog] created successfully.';
GO
