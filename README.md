# Baseplate Log Monitor
**Version 1.0 | PDU Project**

โปรแกรมอ่านไฟล์ Log จากเครื่องจักร Baseplate ส่งข้อมูลเข้า SQL Server แบบ Background  
ทำงานเป็น System Tray App บน Windows 11

---

## โครงสร้างโปรเจค

```
BaseplateLogMonitor/
├── Program.cs                  ← Entry point
├── BaseplateLogMonitor.csproj
├── config.ini                  ← ตั้งค่าทั้งหมดที่นี่
├── Models/
│   ├── AppConfig.cs            ← อ่าน config.ini
│   └── WeightLogEntry.cs       ← Data model
├── Services/
│   ├── AppLogger.cs            ← เขียน error log ไฟล์
│   ├── CsvParser.cs            ← อ่าน/แปลงไฟล์ CSV
│   ├── DatabaseService.cs      ← ติดต่อ SQL Server ผ่าน SP
│   ├── MonitorService.cs       ← Loop หลัก
│   └── StartupHelper.cs        ← Windows startup shortcut
├── UI/
│   ├── TrayApp.cs              ← System Tray icon + menu
│   └── StatusForm.cs           ← Popup แสดงสถานะ
└── SQL/
    ├── 01_CreateTable.sql
    ├── 02_usp_InsertBaseplateLog.sql
    └── 03_usp_GetLastProcessedInfo.sql
```

---

## การติดตั้ง

### 1. เตรียม SQL Server

รัน script ต่อไปนี้บน SQL Server `btdb04` ตามลำดับ:

```
SQL\01_CreateTable.sql
SQL\02_usp_InsertBaseplateLog.sql
SQL\03_usp_GetLastProcessedInfo.sql
```

ตรวจสอบสิทธิ์ user `usrhookparing` ให้มี:
```sql
USE DBHookParing;
GRANT EXECUTE ON dbo.usp_InsertBaseplateLog    TO usrhookparing;
GRANT EXECUTE ON dbo.usp_GetLastProcessedInfo  TO usrhookparing;
GRANT SELECT, INSERT ON dbo.BaseplateWeightLog TO usrhookparing;
```

### 2. Build โปรแกรม

ต้องการ .NET 8 SDK ขึ้นไป:

```bash
cd BaseplateLogMonitor
dotnet restore
dotnet publish -c Release -r win-x64 --self-contained true -o ./publish
```

### 3. ตั้งค่า config.ini

แก้ไขไฟล์ `config.ini` ในโฟลเดอร์เดียวกับ `.exe`:

```ini
[Database]
Server=btdb04
Port=1433
Database=DBHookParing
User=usrhookparing
Password=ใส่รหัสผ่านที่นี่   ← สำคัญ!

[Monitor]
LogFolder=C:\WORKS\Baseplate\RawData\measured data
CheckIntervalMinutes=5
FilePattern=*.csv
LookbackDays=1

[Logging]
AppLogFolder=C:\WORKS\Baseplate\AppLogs
LogRetentionDays=30
```

### 4. รันโปรแกรม

ดับเบิ้ลคลิก `BaseplateLogMonitor.exe`  
โปรแกรมจะ:
- ซ่อนตัวเองและแสดง icon ที่ Notification Area (System Tray)
- สร้าง shortcut ใน Windows Startup อัตโนมัติ (ไม่ต้อง admin)
- เริ่มตรวจ log ทันที แล้วทำซ้ำตาม interval ใน config

---

## การใช้งาน

| Action | ผล |
|--------|-----|
| ดับเบิ้ลคลิก icon | เปิดหน้าต่างสถานะ |
| คลิกขวา → Open Status | เปิดหน้าต่างสถานะ |
| คลิกขวา → Open Log Folder | เปิดโฟลเดอร์ error log |
| คลิกขวา → Exit | ปิดโปรแกรม |

---

## ตาราง SQL

### `BaseplateWeightLog`

| Column | Type | หมายเหตุ |
|--------|------|----------|
| ID | BIGINT IDENTITY | PK |
| LogDate | DATE | วันที่จากไฟล์ |
| LogTime | TIME(0) | เวลาจากไฟล์ |
| CalMP1 | INT | Cal. MP1 |
| CalMP4 | INT | Cal. MP4 |
| UserCode | NVARCHAR(20) | User |
| SeriesNo | NVARCHAR(50) | Series no. (unique key ร่วมกับ Date+Time) |
| DiffMP1to4 | DECIMAL(10,3) | Diff. MP1to4[g] |
| MP1 | DECIMAL(10,3) | MP1[g] |
| MP4 | DECIMAL(10,3) | MP4[g] |
| SourceFile | NVARCHAR(260) | ชื่อไฟล์ต้นทาง |
| InsertedAt | DATETIME2(0) | เวลาที่ insert เข้า DB |

**Unique index**: `LogDate + LogTime + SeriesNo` — ป้องกัน duplicate

---

## Stored Procedures

| SP | หน้าที่ |
|----|---------|
| `usp_InsertBaseplateLog` | Insert 1 row, ตรวจ duplicate ก่อน |
| `usp_GetLastProcessedInfo` | คืน summary stats สำหรับ UI |

---

## Error Log

ไฟล์ log อยู่ที่ `AppLogFolder` ตาม config  
รูปแบบชื่อไฟล์: `AppLog_2026-06-02.txt`  
เก็บไว้ตาม `LogRetentionDays` วัน แล้วลบอัตโนมัติ

---

## Network Reconnection

กรณี DB offline:
- รอบนั้น skip การ insert
- Log warning ลงไฟล์
- รอบถัดไปทดลองเชื่อมต่อใหม่อัตโนมัติ
- ไม่มี data loss เพราะ SP ตรวจ duplicate → ไฟล์เดิมถูก parse ใหม่ได้ทุกรอบ
