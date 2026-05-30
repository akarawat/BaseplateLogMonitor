-- ============================================================
-- Stored Procedure: usp_GetLastProcessedInfo
-- Purpose        : Return summary info for the tray icon tooltip
--                  and the popup UI (last run stats).
-- ============================================================

USE [DBHookParing]
GO

IF OBJECT_ID('dbo.usp_GetLastProcessedInfo', 'P') IS NOT NULL
    DROP PROCEDURE [dbo].[usp_GetLastProcessedInfo];
GO

CREATE PROCEDURE [dbo].[usp_GetLastProcessedInfo]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        COUNT(*)                                    AS [TotalRows],
        MAX([LogDate])                              AS [LastLogDate],
        MAX([InsertedAt])                           AS [LastInsertedAt],
        SUM(CASE WHEN [LogDate] = CAST(GETDATE() AS DATE) THEN 1 ELSE 0 END) AS [TodayRows]
    FROM [dbo].[BaseplateWeightLog];
END
GO

PRINT 'Stored Procedure [usp_GetLastProcessedInfo] created successfully.';
GO
