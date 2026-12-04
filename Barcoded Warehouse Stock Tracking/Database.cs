using System;
using System.Configuration;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace Barcoded_Warehouse_Stock_Tracking
{
    public static class Database
    {
        public static event Action DataChanged; // Global event for data updates
        public static void NotifyDataChanged() => DataChanged?.Invoke();

        private static readonly string ConnectionString = GetConnectionString();

        private static string GetConnectionString()
        {
            var cs = ConfigurationManager.ConnectionStrings["WarehouseDb"]?.ConnectionString;
            if (string.IsNullOrWhiteSpace(cs))
            {
                throw new InvalidOperationException(
                    "Connection string bulunamadı: 'WarehouseDb'. App.config içindeki <connectionStrings> bölümünü kontrol edin.");
            }

            return cs;
        }

        public static SQLiteConnection GetConnection()
        {
            var conn = new SQLiteConnection(ConnectionString);
            return conn;
        }

        public static void EnsureDatabase()
        {
            using (var conn = GetConnection())
            {
                conn.Open();

                using (var pragma = conn.CreateCommand())
                {
                    pragma.CommandText = "PRAGMA foreign_keys = ON;";
                    pragma.ExecuteNonQuery();
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Users (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  Username TEXT NOT NULL UNIQUE,
  PasswordHash TEXT NOT NULL,
  Role TEXT NOT NULL,
  IsActive INTEGER NOT NULL DEFAULT 1,
  CreatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS Products (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  Barcode TEXT NOT NULL UNIQUE,
  Name TEXT NOT NULL,
  UnitPrice REAL NOT NULL,
  CostPrice REAL NOT NULL DEFAULT 0,
  VatRate REAL NOT NULL DEFAULT 0,
  StockQty REAL NOT NULL DEFAULT 0,
  IsActive INTEGER NOT NULL DEFAULT 1,
  Category TEXT NOT NULL DEFAULT '',
  Unit TEXT NOT NULL DEFAULT 'Adet',
  MaterialType TEXT NOT NULL DEFAULT '',
  QualityStandard TEXT NOT NULL DEFAULT '',
  Thickness REAL NOT NULL DEFAULT 0,
  Width REAL NOT NULL DEFAULT 0,
  Length REAL NOT NULL DEFAULT 0,
  TheoreticalWeight REAL NOT NULL DEFAULT 0,
  ShelfLocation TEXT NOT NULL DEFAULT '',
  CriticalStock REAL NOT NULL DEFAULT 5,
  Material TEXT NOT NULL DEFAULT '',
  BoxQty INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS StockMovements (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  ProductId INTEGER NOT NULL,
  BarcodeSnapshot TEXT NOT NULL,
  Quantity REAL NOT NULL,
  Type TEXT NOT NULL,
  Reason TEXT NULL,
  RefType TEXT NULL,
  RefId INTEGER NULL,
  CreatedAt TEXT NOT NULL,
  CreatedByUserId INTEGER NULL,
  FOREIGN KEY(ProductId) REFERENCES Products(Id)
);

CREATE TABLE IF NOT EXISTS Customers (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  Name TEXT NOT NULL,
  Phone TEXT NULL,
  Email TEXT NULL,
  Balance REAL NOT NULL DEFAULT 0,
  IsActive INTEGER NOT NULL DEFAULT 1,
  CreatedAt TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS Sales (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  SaleNo TEXT NOT NULL UNIQUE,
  CustomerId INTEGER NULL,
  Subtotal REAL NOT NULL,
  DiscountTotal REAL NOT NULL,
  GrandTotal REAL NOT NULL,
  Status TEXT NOT NULL,
  CreatedAt TEXT NOT NULL,
  CreatedByUserId INTEGER NULL,
  FOREIGN KEY(CustomerId) REFERENCES Customers(Id)
);

CREATE TABLE IF NOT EXISTS SaleItems (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  SaleId INTEGER NOT NULL,
  ProductId INTEGER NOT NULL,
  BarcodeSnapshot TEXT NOT NULL,
  NameSnapshot TEXT NOT NULL,
  UnitSnapshot TEXT NOT NULL DEFAULT 'Adet',
  UnitPrice REAL NOT NULL,
  Quantity REAL NOT NULL,
  LineTotal REAL NOT NULL,
  FOREIGN KEY(SaleId) REFERENCES Sales(Id),
  FOREIGN KEY(ProductId) REFERENCES Products(Id)
);

CREATE TABLE IF NOT EXISTS Payments (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  SaleId INTEGER NOT NULL,
  Method TEXT NOT NULL,
  Amount REAL NOT NULL,
  CreatedAt TEXT NOT NULL,
  FOREIGN KEY(SaleId) REFERENCES Sales(Id)
);

CREATE TABLE IF NOT EXISTS CustomerTransactions (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  CustomerId INTEGER NOT NULL,
  RefType TEXT NOT NULL,
  RefId INTEGER NOT NULL,
  Amount REAL NOT NULL,
  CreatedAt TEXT NOT NULL,
  FOREIGN KEY(CustomerId) REFERENCES Customers(Id)
);

CREATE TABLE IF NOT EXISTS CustomerCollections (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  CustomerId INTEGER NOT NULL,
  Method TEXT NOT NULL,
  Amount REAL NOT NULL,
  CreatedAt TEXT NOT NULL,
  CreatedByUserId INTEGER NULL,
  FOREIGN KEY(CustomerId) REFERENCES Customers(Id)
);

CREATE TABLE IF NOT EXISTS SaleReturns (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  SaleId INTEGER NOT NULL,
  ReturnNo TEXT NOT NULL UNIQUE,
  Total REAL NOT NULL,
  CreatedAt TEXT NOT NULL,
  CreatedByUserId INTEGER NULL,
  FOREIGN KEY(SaleId) REFERENCES Sales(Id)
);

CREATE TABLE IF NOT EXISTS SaleReturnItems (
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  SaleReturnId INTEGER NOT NULL,
  SaleItemId INTEGER NOT NULL,
  ProductId INTEGER NOT NULL,
  Quantity REAL NOT NULL,
  UnitPrice REAL NOT NULL,
  LineTotal REAL NOT NULL,
  FOREIGN KEY(SaleReturnId) REFERENCES SaleReturns(Id),
  FOREIGN KEY(SaleItemId) REFERENCES SaleItems(Id),
  FOREIGN KEY(ProductId) REFERENCES Products(Id)
);
";
                    cmd.ExecuteNonQuery();
                }

                // migration: add IsActive to Customers if missing
                try
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "ALTER TABLE Customers ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1;";
                        cmd.ExecuteNonQuery();
                    }
                }
                catch { /* already exists or error */ }

                // migrations for Metal & personalization
                foreach (var migration in new[] {
                    "ALTER TABLE Products ADD COLUMN Category TEXT NOT NULL DEFAULT '';",
                    "ALTER TABLE Products ADD COLUMN Material TEXT NOT NULL DEFAULT '';",
                    "ALTER TABLE Products ADD COLUMN ShelfLocation TEXT NOT NULL DEFAULT '';",
                    "ALTER TABLE Products ADD COLUMN BoxQty INTEGER NOT NULL DEFAULT 1;",
                    "ALTER TABLE Products ADD COLUMN CriticalStock REAL NOT NULL DEFAULT 5;",
                    "ALTER TABLE Products ADD COLUMN Unit TEXT NOT NULL DEFAULT 'Adet';",
                    "ALTER TABLE Products ADD COLUMN MaterialType TEXT NOT NULL DEFAULT '';",
                    "ALTER TABLE Products ADD COLUMN QualityStandard TEXT NOT NULL DEFAULT '';",
                    "ALTER TABLE Products ADD COLUMN Thickness REAL NOT NULL DEFAULT 0;",
                    "ALTER TABLE Products ADD COLUMN Width REAL NOT NULL DEFAULT 0;",
                    "ALTER TABLE Products ADD COLUMN Length REAL NOT NULL DEFAULT 0;",
                    "ALTER TABLE Products ADD COLUMN TheoreticalWeight REAL NOT NULL DEFAULT 0;",
                    "ALTER TABLE SaleItems ADD COLUMN UnitSnapshot TEXT NOT NULL DEFAULT 'Adet';"
                })
                {
                    try
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = migration;
                            cmd.ExecuteNonQuery();
                        }
                    }
                    catch { /* already exists or error */ }
                }

                // migration: brute-force koruma kolonları (FailedAttempts, LockoutUntil)
                foreach (var lockMig in new[] {
                    "ALTER TABLE Users ADD COLUMN FailedAttempts INTEGER NOT NULL DEFAULT 0;",
                    "ALTER TABLE Users ADD COLUMN LockoutUntil TEXT NULL;"
                })
                {
                    try
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = lockMig;
                            cmd.ExecuteNonQuery();
                        }
                    }
                    catch { /* already exists */ }
                }

                SeedInitialDataIfEmpty(conn);
            }
        }

        private sealed class SeedProductDef
        {
            public string Barcode;
            public string Name;
            public string Category;
            public string Unit;
            public string Material;
            public string MaterialType;
            public string QualityStandard;
            public double Thickness;
            public double Width;
            public double Length;
            public double TheoreticalWeight;
            public string ShelfLocation;
            public int BoxQty;
            public decimal CriticalStock;
            public decimal CostPrice;
            public decimal UnitPrice;
            public decimal VatRate;
            public decimal OpeningStock;
        }

        public static void SeedInitialDataIfEmpty(SQLiteConnection conn)
        {
            if (conn == null) return;
            if (conn.State != ConnectionState.Open) conn.Open();

            // WarehouseContext tarafında oluşturulan tabloların varlığından emin ol
            using (var cmdEnsure = conn.CreateCommand())
            {
                cmdEnsure.CommandText = @"
CREATE TABLE IF NOT EXISTS Categories (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS Logs (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Level TEXT,
    Action TEXT,
    Details TEXT,
    UserId INTEGER,
    Timestamp TEXT
);
CREATE TABLE IF NOT EXISTS Quotes (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    QuoteNo TEXT NOT NULL,
    CustomerId INTEGER,
    CustomerName TEXT,
    CustomerPhone TEXT,
    CustomerEmail TEXT,
    Subtotal REAL NOT NULL DEFAULT 0,
    DiscountTotal REAL NOT NULL DEFAULT 0,
    GrandTotal REAL NOT NULL DEFAULT 0,
    Status TEXT NOT NULL DEFAULT 'Beklemede',
    ValidUntil TEXT,
    Notes TEXT,
    CreatedAt TEXT NOT NULL,
    CreatedByUserId INTEGER
);
CREATE TABLE IF NOT EXISTS QuoteItems (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    QuoteId INTEGER NOT NULL,
    ProductId INTEGER NOT NULL,
    Barcode TEXT,
    ProductName TEXT,
    Unit TEXT NOT NULL DEFAULT 'Adet',
    Quantity REAL NOT NULL DEFAULT 1,
    UnitPrice REAL NOT NULL DEFAULT 0,
    LineTotal REAL NOT NULL DEFAULT 0
);";
                cmdEnsure.ExecuteNonQuery();
            }

            // Varsayılan kategoriler yoksa ekle (veya ürünler boşken eski sektör kategorileri kaldıysa güncelle)
            using (var cmdProdCnt = conn.CreateCommand())
            {
                cmdProdCnt.CommandText = "SELECT COUNT(1) FROM Products;";
                long pCount = Convert.ToInt64(cmdProdCnt.ExecuteScalar() ?? 0L);

                if (pCount == 0)
                {
                    using (var cmdLegacy = conn.CreateCommand())
                    {
                        cmdLegacy.CommandText = "SELECT COUNT(1) FROM Categories WHERE Name IN ('Kutu Profil', 'Sanayi & Boru', 'Sac Grubu (DKP/Siyah/Galvaniz)');";
                        if (Convert.ToInt64(cmdLegacy.ExecuteScalar() ?? 0L) > 0)
                        {
                            using (var cmdDelCat = conn.CreateCommand())
                            {
                                cmdDelCat.CommandText = "DELETE FROM Categories; DELETE FROM sqlite_sequence WHERE name = 'Categories';";
                                cmdDelCat.ExecuteNonQuery();
                            }
                        }
                    }
                }
            }

            using (var cmdCatCount = conn.CreateCommand())
            {
                cmdCatCount.CommandText = "SELECT COUNT(1) FROM Categories;";
                if (Convert.ToInt64(cmdCatCount.ExecuteScalar() ?? 0L) == 0)
                {
                    using (var cmdCatSeed = conn.CreateCommand())
                    {
                        cmdCatSeed.CommandText = @"
INSERT INTO Categories (Name, CreatedAt) VALUES ('İşlemci (CPU)', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Ekran Kartı (GPU)', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Anakart', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('RAM (Bellek)', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Depolama (SSD & HDD)', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Kasa & Güç Kaynağı (PSU)', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Soğutma & Fan', datetime('now'));
INSERT INTO Categories (Name, CreatedAt) VALUES ('Monitör & Çevre Birimleri', datetime('now'));";
                        cmdCatSeed.ExecuteNonQuery();
                    }
                }
            }

            // Kullanıcı bilerek fabrika sıfırlaması yaptıysa veya ürün zaten varsa tohumlama yapma
            using (var cmdCheck = conn.CreateCommand())
            {
                cmdCheck.CommandText = "SELECT COUNT(1) FROM Products;";
                if (Convert.ToInt64(cmdCheck.ExecuteScalar() ?? 0L) > 0) return;
            }

            using (var cmdResetCheck = conn.CreateCommand())
            {
                cmdResetCheck.CommandText = "SELECT COUNT(1) FROM Logs WHERE Action = 'FACTORY_RESET';";
                if (Convert.ToInt64(cmdResetCheck.ExecuteScalar() ?? 0L) > 0) return;
            }

            var seedProducts = new[]
            {
                // 1. İşlemci (CPU)
                new SeedProductDef { Barcode = "8690002001011", Name = "AMD Ryzen 5 7600X 4.7GHz AM5 İşlemci", Category = "İşlemci (CPU)", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "İşlemci", QualityStandard = "AM5 / 6 Çekirdek", Thickness = 0, Width = 40, Length = 0.04, TheoreticalWeight = 0.15, ShelfLocation = "A-01", BoxQty = 1, CriticalStock = 5, CostPrice = 6450.00m, UnitPrice = 7890.00m, VatRate = 20, OpeningStock = 25 },
                new SeedProductDef { Barcode = "8690002001028", Name = "Intel Core i5-14600K 3.5GHz LGA1700 İşlemci", Category = "İşlemci (CPU)", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "İşlemci", QualityStandard = "LGA1700 / 14 Çekirdek", Thickness = 0, Width = 37.5, Length = 0.045, TheoreticalWeight = 0.18, ShelfLocation = "A-02", BoxQty = 1, CriticalStock = 5, CostPrice = 9200.00m, UnitPrice = 11250.00m, VatRate = 20, OpeningStock = 18 },
                new SeedProductDef { Barcode = "8690002001035", Name = "AMD Ryzen 7 7800X3D 4.2GHz AM5 İşlemci", Category = "İşlemci (CPU)", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "İşlemci", QualityStandard = "AM5 / 3D V-Cache", Thickness = 0, Width = 40, Length = 0.04, TheoreticalWeight = 0.16, ShelfLocation = "A-03", BoxQty = 1, CriticalStock = 6, CostPrice = 12900.00m, UnitPrice = 15490.00m, VatRate = 20, OpeningStock = 6 },

                // 2. Ekran Kartı (GPU)
                new SeedProductDef { Barcode = "8690002002018", Name = "ASUS Dual GeForce RTX 4060 OC 8GB GDDR6", Category = "Ekran Kartı (GPU)", Unit = "Adet", Material = "Alüminyum Soğutucu", MaterialType = "Ekran Kartı", QualityStandard = "PCIe 4.0 / 8GB", Thickness = 49, Width = 227, Length = 0.123, TheoreticalWeight = 0.95, ShelfLocation = "B-01", BoxQty = 1, CriticalStock = 5, CostPrice = 11200.00m, UnitPrice = 13490.00m, VatRate = 20, OpeningStock = 20 },
                new SeedProductDef { Barcode = "8690002002025", Name = "MSI Gaming X Slim RTX 4070 Super 12GB", Category = "Ekran Kartı (GPU)", Unit = "Adet", Material = "Bakır / Isı Borulu", MaterialType = "Ekran Kartı", QualityStandard = "PCIe 4.0 / 12GB", Thickness = 46, Width = 307, Length = 0.125, TheoreticalWeight = 1.25, ShelfLocation = "B-02", BoxQty = 1, CriticalStock = 5, CostPrice = 24800.00m, UnitPrice = 29490.00m, VatRate = 20, OpeningStock = 5 },
                new SeedProductDef { Barcode = "8690002002032", Name = "Sapphire Pulse AMD Radeon RX 7800 XT 16GB", Category = "Ekran Kartı (GPU)", Unit = "Adet", Material = "Alüminyum Soğutucu", MaterialType = "Ekran Kartı", QualityStandard = "PCIe 4.0 / 16GB", Thickness = 52, Width = 280, Length = 0.128, TheoreticalWeight = 1.18, ShelfLocation = "B-03", BoxQty = 1, CriticalStock = 4, CostPrice = 18900.00m, UnitPrice = 22750.00m, VatRate = 20, OpeningStock = 12 },

                // 3. Anakart
                new SeedProductDef { Barcode = "8690002003015", Name = "MSI B650 Gaming Plus WIFI AM5 ATX Anakart", Category = "Anakart", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "Anakart", QualityStandard = "AM5 / DDR5 / ATX", Thickness = 30, Width = 244, Length = 0.305, TheoreticalWeight = 1.45, ShelfLocation = "C-01", BoxQty = 1, CriticalStock = 5, CostPrice = 6100.00m, UnitPrice = 7450.00m, VatRate = 20, OpeningStock = 22 },
                new SeedProductDef { Barcode = "8690002003022", Name = "ASUS TUF Gaming B760M-Plus WIFI II Anakart", Category = "Anakart", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "Anakart", QualityStandard = "LGA1700 / DDR5 / mATX", Thickness = 30, Width = 244, Length = 0.244, TheoreticalWeight = 1.30, ShelfLocation = "C-02", BoxQty = 1, CriticalStock = 5, CostPrice = 5800.00m, UnitPrice = 6990.00m, VatRate = 20, OpeningStock = 16 },
                new SeedProductDef { Barcode = "8690002003039", Name = "Gigabyte X670E Aorus Master AM5 Anakart", Category = "Anakart", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "Anakart", QualityStandard = "AM5 / PCIe 5.0 / E-ATX", Thickness = 35, Width = 269, Length = 0.305, TheoreticalWeight = 2.10, ShelfLocation = "C-03", BoxQty = 1, CriticalStock = 3, CostPrice = 16500.00m, UnitPrice = 19890.00m, VatRate = 20, OpeningStock = 8 },

                // 4. RAM (Bellek)
                new SeedProductDef { Barcode = "8690002004012", Name = "Corsair Vengeance RGB 32GB (2x16) DDR5 6000MHz", Category = "RAM (Bellek)", Unit = "Adet", Material = "Alüminyum Soğutucu", MaterialType = "RAM", QualityStandard = "DDR5 CL30", Thickness = 7, Width = 135, Length = 0.044, TheoreticalWeight = 0.12, ShelfLocation = "D-01", BoxQty = 1, CriticalStock = 8, CostPrice = 3850.00m, UnitPrice = 4690.00m, VatRate = 20, OpeningStock = 38 },
                new SeedProductDef { Barcode = "8690002004029", Name = "Kingston Fury Beast 16GB (2x8) DDR4 3600MHz", Category = "RAM (Bellek)", Unit = "Adet", Material = "Alüminyum Soğutucu", MaterialType = "RAM", QualityStandard = "DDR4 CL17", Thickness = 7, Width = 133, Length = 0.034, TheoreticalWeight = 0.09, ShelfLocation = "D-02", BoxQty = 1, CriticalStock = 10, CostPrice = 1450.00m, UnitPrice = 1850.00m, VatRate = 20, OpeningStock = 45 },
                new SeedProductDef { Barcode = "8690002004036", Name = "G.Skill Trident Z5 Neo RGB 64GB (2x32) DDR5", Category = "RAM (Bellek)", Unit = "Adet", Material = "Alüminyum Soğutucu", MaterialType = "RAM", QualityStandard = "DDR5 6000MHz EXPO", Thickness = 7, Width = 135, Length = 0.044, TheoreticalWeight = 0.14, ShelfLocation = "D-03", BoxQty = 1, CriticalStock = 4, CostPrice = 7900.00m, UnitPrice = 9490.00m, VatRate = 20, OpeningStock = 14 },

                // 5. Depolama (SSD & HDD)
                new SeedProductDef { Barcode = "8690002005019", Name = "Samsung 990 PRO 1TB 7450MB/s NVMe M.2 SSD", Category = "Depolama (SSD & HDD)", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "NVMe SSD", QualityStandard = "PCIe 4.0 x4", Thickness = 2.3, Width = 22, Length = 0.08, TheoreticalWeight = 0.05, ShelfLocation = "E-01", BoxQty = 1, CriticalStock = 10, CostPrice = 3200.00m, UnitPrice = 3950.00m, VatRate = 20, OpeningStock = 40 },
                new SeedProductDef { Barcode = "8690002005026", Name = "Kingston KC3000 2TB 7000MB/s NVMe M.2 SSD", Category = "Depolama (SSD & HDD)", Unit = "Adet", Material = "PCB / Elektronik", MaterialType = "NVMe SSD", QualityStandard = "PCIe 4.0 x4", Thickness = 3.5, Width = 22, Length = 0.08, TheoreticalWeight = 0.06, ShelfLocation = "E-02", BoxQty = 1, CriticalStock = 6, CostPrice = 5100.00m, UnitPrice = 6290.00m, VatRate = 20, OpeningStock = 24 },
                new SeedProductDef { Barcode = "8690002005033", Name = "Seagate Barracuda 2TB 7200RPM 3.5\" SATA HDD", Category = "Depolama (SSD & HDD)", Unit = "Adet", Material = "Alüminyum", MaterialType = "HDD", QualityStandard = "SATA III 256MB", Thickness = 20, Width = 101.6, Length = 0.147, TheoreticalWeight = 0.42, ShelfLocation = "E-03", BoxQty = 1, CriticalStock = 8, CostPrice = 1850.00m, UnitPrice = 2350.00m, VatRate = 20, OpeningStock = 30 },

                // 6. Kasa & Güç Kaynağı (PSU)
                new SeedProductDef { Barcode = "8690002006016", Name = "Corsair 4000D Airflow Temperli Cam Mid-Tower Kasa", Category = "Kasa & Güç Kaynağı (PSU)", Unit = "Adet", Material = "Temperli Cam / Çelik", MaterialType = "Bilgisayar Kasası", QualityStandard = "ATX / Mid-Tower", Thickness = 230, Width = 453, Length = 0.466, TheoreticalWeight = 7.85, ShelfLocation = "F-01", BoxQty = 1, CriticalStock = 5, CostPrice = 3100.00m, UnitPrice = 3890.00m, VatRate = 20, OpeningStock = 18 },
                new SeedProductDef { Barcode = "8690002006023", Name = "MSI MAG A750GL PCIE5 750W 80+ Gold Modüler PSU", Category = "Kasa & Güç Kaynağı (PSU)", Unit = "Adet", Material = "Çelik", MaterialType = "Güç Kaynağı", QualityStandard = "ATX 3.0 / 80+ Gold", Thickness = 86, Width = 150, Length = 0.14, TheoreticalWeight = 2.15, ShelfLocation = "F-02", BoxQty = 1, CriticalStock = 6, CostPrice = 3450.00m, UnitPrice = 4290.00m, VatRate = 20, OpeningStock = 22 },
                new SeedProductDef { Barcode = "8690002006030", Name = "NZXT H9 Flow Çift Bölmeli ATX Oyuncu Kasası", Category = "Kasa & Güç Kaynağı (PSU)", Unit = "Adet", Material = "Temperli Cam / Çelik", MaterialType = "Bilgisayar Kasası", QualityStandard = "ATX / Dual-Chamber", Thickness = 290, Width = 466, Length = 0.495, TheoreticalWeight = 12.10, ShelfLocation = "F-03", BoxQty = 1, CriticalStock = 4, CostPrice = 5400.00m, UnitPrice = 6690.00m, VatRate = 20, OpeningStock = 10 },

                // 7. Soğutma & Fan
                new SeedProductDef { Barcode = "8690002007013", Name = "Arctic Liquid Freezer III 360 ARGB Sıvı Soğutucu", Category = "Soğutma & Fan", Unit = "Adet", Material = "Bakır / Isı Borulu", MaterialType = "Sıvı Soğutma", QualityStandard = "360mm Radyatör", Thickness = 38, Width = 120, Length = 0.398, TheoreticalWeight = 1.85, ShelfLocation = "G-01", BoxQty = 1, CriticalStock = 6, CostPrice = 3900.00m, UnitPrice = 4850.00m, VatRate = 20, OpeningStock = 6 },
                new SeedProductDef { Barcode = "8690002007020", Name = "Thermalright Peerless Assassin 120 SE Hava Soğutucu", Category = "Soğutma & Fan", Unit = "Adet", Material = "Bakır / Isı Borulu", MaterialType = "Hava Soğutucu", QualityStandard = "Çift Kule / 6 Isı Borusu", Thickness = 110, Width = 125, Length = 0.155, TheoreticalWeight = 0.98, ShelfLocation = "G-02", BoxQty = 1, CriticalStock = 8, CostPrice = 1250.00m, UnitPrice = 1650.00m, VatRate = 20, OpeningStock = 28 },
                new SeedProductDef { Barcode = "8690002007037", Name = "Lian Li UNI FAN SL-INF 120 ARGB 3'lü Fan Seti", Category = "Soğutma & Fan", Unit = "Kutu", Material = "ABS / Polikarbon", MaterialType = "Kasa Fanı", QualityStandard = "120mm PWM / Kontrolcülü", Thickness = 25, Width = 120, Length = 0.12, TheoreticalWeight = 0.65, ShelfLocation = "G-03", BoxQty = 3, CriticalStock = 6, CostPrice = 2750.00m, UnitPrice = 3450.00m, VatRate = 20, OpeningStock = 16 },

                // 8. Monitör & Çevre Birimleri
                new SeedProductDef { Barcode = "8690002008010", Name = "ASUS TUF Gaming VG27AQ 27\" 2K 165Hz IPS Monitör", Category = "Monitör & Çevre Birimleri", Unit = "Adet", Material = "ABS / Polikarbon", MaterialType = "Monitör", QualityStandard = "2560x1440 / 1ms IPS", Thickness = 52, Width = 620, Length = 0.363, TheoreticalWeight = 5.80, ShelfLocation = "H-01", BoxQty = 1, CriticalStock = 5, CostPrice = 7800.00m, UnitPrice = 9690.00m, VatRate = 20, OpeningStock = 19 },
                new SeedProductDef { Barcode = "8690002008027", Name = "Logitech G Pro X Superlight 2 Kablosuz Mouse", Category = "Monitör & Çevre Birimleri", Unit = "Adet", Material = "ABS / Polikarbon", MaterialType = "Mouse", QualityStandard = "HERO 2 32K / 60g", Thickness = 40, Width = 63.5, Length = 0.125, TheoreticalWeight = 0.06, ShelfLocation = "H-02", BoxQty = 1, CriticalStock = 8, CostPrice = 4100.00m, UnitPrice = 5190.00m, VatRate = 20, OpeningStock = 32 },
                new SeedProductDef { Barcode = "8690002008034", Name = "SteelSeries Apex Pro TKL Mekanik Oyuncu Klavyesi", Category = "Monitör & Çevre Birimleri", Unit = "Adet", Material = "Alüminyum", MaterialType = "Klavye", QualityStandard = "OmniPoint 2.0 / TKL", Thickness = 42, Width = 355, Length = 0.128, TheoreticalWeight = 0.96, ShelfLocation = "H-03", BoxQty = 1, CriticalStock = 5, CostPrice = 5600.00m, UnitPrice = 6990.00m, VatRate = 20, OpeningStock = 20 }
            };

            using (var tx = conn.BeginTransaction())
            {
                try
                {
                    var now = DateTime.Now;
                    string openDt = now.AddDays(-5).ToString("s", CultureInfo.InvariantCulture);

                    var productIds = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    var productByBarcode = new Dictionary<string, SeedProductDef>(StringComparer.OrdinalIgnoreCase);

                    foreach (var sp in seedProducts)
                    {
                        productByBarcode[sp.Barcode] = sp;
                        long pid;
                        using (var cmdProd = conn.CreateCommand())
                        {
                            cmdProd.Transaction = tx;
                            cmdProd.CommandText = @"
INSERT INTO Products(
    Barcode, Name, UnitPrice, CostPrice, VatRate, StockQty, IsActive,
    Category, Unit, MaterialType, QualityStandard,
    Thickness, Width, Length, TheoreticalWeight,
    ShelfLocation, CriticalStock, Material, BoxQty
) VALUES(
    @b, @n, @up, @cp, @vat, @sq, 1,
    @cat, @unit, @mt, @qs,
    @th, @w, @l, @tw,
    @shelf, @crit, @mat, @box
);
SELECT last_insert_rowid();";
                            cmdProd.Parameters.AddWithValue("@b", sp.Barcode);
                            cmdProd.Parameters.AddWithValue("@n", sp.Name);
                            cmdProd.Parameters.AddWithValue("@up", sp.UnitPrice);
                            cmdProd.Parameters.AddWithValue("@cp", sp.CostPrice);
                            cmdProd.Parameters.AddWithValue("@vat", sp.VatRate);
                            cmdProd.Parameters.AddWithValue("@sq", sp.OpeningStock);
                            cmdProd.Parameters.AddWithValue("@cat", sp.Category);
                            cmdProd.Parameters.AddWithValue("@unit", sp.Unit);
                            cmdProd.Parameters.AddWithValue("@mt", sp.MaterialType);
                            cmdProd.Parameters.AddWithValue("@qs", sp.QualityStandard);
                            cmdProd.Parameters.AddWithValue("@th", sp.Thickness);
                            cmdProd.Parameters.AddWithValue("@w", sp.Width);
                            cmdProd.Parameters.AddWithValue("@l", sp.Length);
                            cmdProd.Parameters.AddWithValue("@tw", sp.TheoreticalWeight);
                            cmdProd.Parameters.AddWithValue("@shelf", sp.ShelfLocation);
                            cmdProd.Parameters.AddWithValue("@crit", sp.CriticalStock);
                            cmdProd.Parameters.AddWithValue("@mat", sp.Material);
                            cmdProd.Parameters.AddWithValue("@box", sp.BoxQty);
                            pid = (long)(cmdProd.ExecuteScalar() ?? 0L);
                        }
                        productIds[sp.Barcode] = pid;

                        using (var cmdOpenMv = conn.CreateCommand())
                        {
                            cmdOpenMv.Transaction = tx;
                            cmdOpenMv.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, 'Giriş', 'Açılış Stoğu', 'Manual', NULL, @dt, NULL);";
                            cmdOpenMv.Parameters.AddWithValue("@pid", pid);
                            cmdOpenMv.Parameters.AddWithValue("@b", sp.Barcode);
                            cmdOpenMv.Parameters.AddWithValue("@q", sp.OpeningStock);
                            cmdOpenMv.Parameters.AddWithValue("@dt", openDt);
                            cmdOpenMv.ExecuteNonQuery();
                        }
                    }

                    // Örnek Müşteriler (sadece Customers boşsa)
                    var customerIds = new List<long>();
                    long existingCustCount = 0;
                    using (var cmdCustCnt = conn.CreateCommand())
                    {
                        cmdCustCnt.Transaction = tx;
                        cmdCustCnt.CommandText = "SELECT COUNT(1) FROM Customers;";
                        existingCustCount = Convert.ToInt64(cmdCustCnt.ExecuteScalar() ?? 0L);
                    }

                    if (existingCustCount == 0)
                    {
                        var customers = new[]
                        {
                            ("Nova Teknoloji Sistemleri Ltd. Şti.", "0532 410 22 10", "satis@novateknoloji.com.tr"),
                            ("Vega Gaming Cafe & Esports", "0542 318 45 60", "yonetim@vegagaming.com"),
                            ("Poyraz Kurumsal Bilişim A.Ş.", "0533 789 14 25", "tedarik@poyrazbilisim.com.tr"),
                            ("Atlas Teknik Servis & Donanım", "0505 612 88 90", "servis@atlasteknik.com")
                        };

                        foreach (var c in customers)
                        {
                            using (var cmdC = conn.CreateCommand())
                            {
                                cmdC.Transaction = tx;
                                cmdC.CommandText = @"
INSERT INTO Customers(Name, Phone, Email, Balance, IsActive, CreatedAt)
VALUES(@n, @p, @e, 0, 1, @dt);
SELECT last_insert_rowid();";
                                cmdC.Parameters.AddWithValue("@n", c.Item1);
                                cmdC.Parameters.AddWithValue("@p", c.Item2);
                                cmdC.Parameters.AddWithValue("@e", c.Item3);
                                cmdC.Parameters.AddWithValue("@dt", openDt);
                                customerIds.Add((long)(cmdC.ExecuteScalar() ?? 0L));
                            }
                        }
                    }

                    // Örnek Satışlar (Dashboard, Analiz, Raporlar ve Cari için)
                    void InsertSeedSale(string saleNo, long? custId, DateTime dt, decimal discount, string payMethod, decimal paidAmount, params (string Barcode, decimal Qty)[] lines)
                    {
                        decimal sub = 0m;
                        foreach (var l in lines)
                        {
                            sub += productByBarcode[l.Barcode].UnitPrice * l.Qty;
                        }
                        decimal grand = sub - discount;
                        string dtStr = dt.ToString("s", CultureInfo.InvariantCulture);

                        long saleId;
                        using (var cmdSale = conn.CreateCommand())
                        {
                            cmdSale.Transaction = tx;
                            cmdSale.CommandText = @"
INSERT INTO Sales(SaleNo, CustomerId, Subtotal, DiscountTotal, GrandTotal, Status, CreatedAt, CreatedByUserId)
VALUES(@no, @cid, @sub, @disc, @grand, 'Completed', @dt, NULL);
SELECT last_insert_rowid();";
                            cmdSale.Parameters.AddWithValue("@no", saleNo);
                            cmdSale.Parameters.AddWithValue("@cid", custId.HasValue ? (object)custId.Value : DBNull.Value);
                            cmdSale.Parameters.AddWithValue("@sub", sub);
                            cmdSale.Parameters.AddWithValue("@disc", discount);
                            cmdSale.Parameters.AddWithValue("@grand", grand);
                            cmdSale.Parameters.AddWithValue("@dt", dtStr);
                            saleId = (long)(cmdSale.ExecuteScalar() ?? 0L);
                        }

                        foreach (var l in lines)
                        {
                            var sp = productByBarcode[l.Barcode];
                            long pid = productIds[l.Barcode];

                            using (var cmdItem = conn.CreateCommand())
                            {
                                cmdItem.Transaction = tx;
                                cmdItem.CommandText = @"
INSERT INTO SaleItems(SaleId, ProductId, BarcodeSnapshot, NameSnapshot, UnitSnapshot, UnitPrice, Quantity, LineTotal)
VALUES(@sid, @pid, @b, @n, @u, @p, @q, @lt);";
                                cmdItem.Parameters.AddWithValue("@sid", saleId);
                                cmdItem.Parameters.AddWithValue("@pid", pid);
                                cmdItem.Parameters.AddWithValue("@b", sp.Barcode);
                                cmdItem.Parameters.AddWithValue("@n", sp.Name);
                                cmdItem.Parameters.AddWithValue("@u", sp.Unit);
                                cmdItem.Parameters.AddWithValue("@p", sp.UnitPrice);
                                cmdItem.Parameters.AddWithValue("@q", l.Qty);
                                cmdItem.Parameters.AddWithValue("@lt", sp.UnitPrice * l.Qty);
                                cmdItem.ExecuteNonQuery();
                            }

                            using (var cmdUpd = conn.CreateCommand())
                            {
                                cmdUpd.Transaction = tx;
                                cmdUpd.CommandText = "UPDATE Products SET StockQty = StockQty - @q WHERE Id = @pid;";
                                cmdUpd.Parameters.AddWithValue("@q", l.Qty);
                                cmdUpd.Parameters.AddWithValue("@pid", pid);
                                cmdUpd.ExecuteNonQuery();
                            }

                            using (var cmdMv = conn.CreateCommand())
                            {
                                cmdMv.Transaction = tx;
                                cmdMv.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, 'Çıkış', 'Sale', 'Sale', @rid, @dt, NULL);";
                                cmdMv.Parameters.AddWithValue("@pid", pid);
                                cmdMv.Parameters.AddWithValue("@b", sp.Barcode);
                                cmdMv.Parameters.AddWithValue("@q", -l.Qty);
                                cmdMv.Parameters.AddWithValue("@rid", saleId);
                                cmdMv.Parameters.AddWithValue("@dt", dtStr);
                                cmdMv.ExecuteNonQuery();
                            }
                        }

                        if (paidAmount > 0)
                        {
                            using (var cmdPay = conn.CreateCommand())
                            {
                                cmdPay.Transaction = tx;
                                cmdPay.CommandText = "INSERT INTO Payments(SaleId, Method, Amount, CreatedAt) VALUES(@sid, @m, @a, @dt);";
                                cmdPay.Parameters.AddWithValue("@sid", saleId);
                                cmdPay.Parameters.AddWithValue("@m", payMethod);
                                cmdPay.Parameters.AddWithValue("@a", paidAmount);
                                cmdPay.Parameters.AddWithValue("@dt", dtStr);
                                cmdPay.ExecuteNonQuery();
                            }
                        }

                        if (custId.HasValue && grand - paidAmount > 0.01m)
                        {
                            decimal due = grand - paidAmount;
                            using (var cmdTx = conn.CreateCommand())
                            {
                                cmdTx.Transaction = tx;
                                cmdTx.CommandText = "INSERT INTO CustomerTransactions(CustomerId, RefType, RefId, Amount, CreatedAt) VALUES(@c, 'Sale', @r, @a, @dt);";
                                cmdTx.Parameters.AddWithValue("@c", custId.Value);
                                cmdTx.Parameters.AddWithValue("@r", saleId);
                                cmdTx.Parameters.AddWithValue("@a", due);
                                cmdTx.Parameters.AddWithValue("@dt", dtStr);
                                cmdTx.ExecuteNonQuery();
                            }
                            using (var cmdBal = conn.CreateCommand())
                            {
                                cmdBal.Transaction = tx;
                                cmdBal.CommandText = "UPDATE Customers SET Balance = Balance + @a WHERE Id = @c;";
                                cmdBal.Parameters.AddWithValue("@a", due);
                                cmdBal.Parameters.AddWithValue("@c", custId.Value);
                                cmdBal.ExecuteNonQuery();
                            }
                        }
                    }

                    long? c1 = customerIds.Count > 0 ? (long?)customerIds[0] : null;
                    long? c2 = customerIds.Count > 1 ? (long?)customerIds[1] : null;
                    long? c3 = customerIds.Count > 2 ? (long?)customerIds[2] : null;
                    long? c4 = customerIds.Count > 3 ? (long?)customerIds[3] : null;

                    InsertSeedSale("PSD-2026-0001", c1, now.AddDays(-3), 1780.00m, "Card", 65000.00m,
                        ("8690002001011", 3m), ("8690002003015", 3m), ("8690002008010", 4m));

                    InsertSeedSale("PSD-2026-0002", c2, now.AddDays(-2), 0m, "Cash", 35000.00m,
                        ("8690002001028", 2m), ("8690002004012", 4m), ("8690002006016", 2m));

                    InsertSeedSale("PSD-2026-0003", c3, now.AddDays(-1), 1050.00m, "Card", 85000.00m,
                        ("8690002002018", 3m), ("8690002005026", 2m), ("8690002005033", 3m), ("8690002008027", 5m));

                    InsertSeedSale("PSD-2026-0004", c4, now.AddHours(-2), 0m, "Cash", 80140.00m,
                        ("8690002001035", 2m), ("8690002005019", 4m), ("8690002008010", 2m), ("8690002008034", 2m));

                    InsertSeedSale("PSD-2026-0005", null, now.AddMinutes(-30), 0m, "Card", 87420.00m,
                        ("8690002002025", 2m), ("8690002003022", 1m), ("8690002007013", 3m), ("8690002007037", 2m));

                    // Örnek Fiyat Teklifleri
                    long quoteCnt = 0;
                    using (var cmdQCnt = conn.CreateCommand())
                    {
                        cmdQCnt.Transaction = tx;
                        cmdQCnt.CommandText = "SELECT COUNT(1) FROM Quotes;";
                        quoteCnt = Convert.ToInt64(cmdQCnt.ExecuteScalar() ?? 0L);
                    }

                    if (quoteCnt == 0)
                    {
                        void InsertSeedQuote(string qNo, long? custId, string cName, string cPhone, string cEmail, string status, string notes, decimal disc, DateTime dt, DateTime validUntil, params (string Barcode, decimal Qty)[] lines)
                        {
                            decimal sub = 0m;
                            foreach (var l in lines)
                            {
                                sub += productByBarcode[l.Barcode].UnitPrice * l.Qty;
                            }
                            decimal grand = sub - disc;

                            long qid;
                            using (var cmdQ = conn.CreateCommand())
                            {
                                cmdQ.Transaction = tx;
                                cmdQ.CommandText = @"
INSERT INTO Quotes(QuoteNo, CustomerId, CustomerName, CustomerPhone, CustomerEmail, Subtotal, DiscountTotal, GrandTotal, Status, ValidUntil, Notes, CreatedAt, CreatedByUserId)
VALUES(@no, @cid, @cn, @cp, @ce, @sub, @disc, @grand, @st, @vu, @notes, @dt, NULL);
SELECT last_insert_rowid();";
                                cmdQ.Parameters.AddWithValue("@no", qNo);
                                cmdQ.Parameters.AddWithValue("@cid", custId.HasValue ? (object)custId.Value : DBNull.Value);
                                cmdQ.Parameters.AddWithValue("@cn", cName);
                                cmdQ.Parameters.AddWithValue("@cp", cPhone);
                                cmdQ.Parameters.AddWithValue("@ce", cEmail);
                                cmdQ.Parameters.AddWithValue("@sub", sub);
                                cmdQ.Parameters.AddWithValue("@disc", disc);
                                cmdQ.Parameters.AddWithValue("@grand", grand);
                                cmdQ.Parameters.AddWithValue("@st", status);
                                cmdQ.Parameters.AddWithValue("@vu", validUntil.ToString("s", CultureInfo.InvariantCulture));
                                cmdQ.Parameters.AddWithValue("@notes", notes);
                                cmdQ.Parameters.AddWithValue("@dt", dt.ToString("s", CultureInfo.InvariantCulture));
                                qid = (long)(cmdQ.ExecuteScalar() ?? 0L);
                            }

                            foreach (var l in lines)
                            {
                                var sp = productByBarcode[l.Barcode];
                                long pid = productIds[l.Barcode];
                                using (var cmdQI = conn.CreateCommand())
                                {
                                    cmdQI.Transaction = tx;
                                    cmdQI.CommandText = @"
INSERT INTO QuoteItems(QuoteId, ProductId, Barcode, ProductName, Unit, Quantity, UnitPrice, LineTotal)
VALUES(@qid, @pid, @b, @pn, @u, @qty, @up, @lt);";
                                    cmdQI.Parameters.AddWithValue("@qid", qid);
                                    cmdQI.Parameters.AddWithValue("@pid", pid);
                                    cmdQI.Parameters.AddWithValue("@b", sp.Barcode);
                                    cmdQI.Parameters.AddWithValue("@pn", sp.Name);
                                    cmdQI.Parameters.AddWithValue("@u", sp.Unit);
                                    cmdQI.Parameters.AddWithValue("@qty", l.Qty);
                                    cmdQI.Parameters.AddWithValue("@up", sp.UnitPrice);
                                    cmdQI.Parameters.AddWithValue("@lt", sp.UnitPrice * l.Qty);
                                    cmdQI.ExecuteNonQuery();
                                }
                            }
                        }

                        InsertSeedQuote("TKL-2026-0001", c1, "Nova Teknoloji Sistemleri Ltd. Şti.", "0532 410 22 10", "satis@novateknoloji.com.tr",
                            "Beklemede", "Tüm parçalar 2 yıl resmi distribütör garantilidir. Montaj dahil değildir.", 1700.00m,
                            now.AddDays(-1), now.AddDays(14),
                            ("8690002001011", 5m), ("8690002003015", 5m));

                        InsertSeedQuote("TKL-2026-0002", c3, "Poyraz Kurumsal Bilişim A.Ş.", "0533 789 14 25", "tedarik@poyrazbilisim.com.tr",
                            "Kabul Edildi", "Kurumsal teslimat için stok rezervasyonu yapılmıştır.", 0m,
                            now.AddHours(-4), now.AddDays(11),
                            ("8690002002032", 2m), ("8690002006023", 4m));
                    }

                    using (var cmdLog = conn.CreateCommand())
                    {
                        cmdLog.Transaction = tx;
                        cmdLog.CommandText = @"
INSERT INTO Logs(Level, Action, Details, UserId, Timestamp)
VALUES('INFO', 'INITIAL_SEED', 'Poseidon Depo Stok başlangıç ürün, müşteri, satış ve teklif verileri yüklendi.', NULL, @ts);";
                        cmdLog.Parameters.AddWithValue("@ts", now.ToString("s", CultureInfo.InvariantCulture));
                        cmdLog.ExecuteNonQuery();
                    }

                    tx.Commit();
                }
                catch
                {
                    tx.Rollback();
                    throw;
                }
            }
        }

        public static bool HasAnyUser()
        {
            using (var conn = GetConnection())
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(1) FROM Users";
                    return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;
                }
            }
        }

        // ────────────────────────────────────────────────────────────
        //  Brute-Force Koruma
        // ────────────────────────────────────────────────────────────

        // Giriş denemesi öncesinde çağrılır.
        // locked=true → kilit süresini, attempts → şimdiye kadarki sayıyı döner.
        // Süre dolmuşsa otomatik olarak FailedAttempts ve LockoutUntil veritabanında sıfırlanır.
        public static (bool Locked, DateTime? LockoutUntil, int Attempts) GetLockoutStatus(string username)
        {
            if (string.IsNullOrWhiteSpace(username)) return (false, null, 0);

            using (var conn = GetConnection())
            {
                conn.Open();
                long id = -1;
                int attempts = 0;
                DateTime? lockUntil = null;

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Id, FailedAttempts, LockoutUntil FROM Users WHERE LOWER(Username) = LOWER(@u) AND IsActive = 1";
                    cmd.Parameters.AddWithValue("@u", username.Trim());
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return (false, null, 0);
                        id = r.GetInt64(0);
                        attempts = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                        string rawUntil = r.IsDBNull(2) ? null : r.GetString(2);
                        if (!string.IsNullOrEmpty(rawUntil) &&
                            DateTime.TryParse(rawUntil, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                        {
                            lockUntil = dt.ToUniversalTime();
                        }
                    }
                }

                if (lockUntil.HasValue)
                {
                    if (lockUntil.Value > DateTime.UtcNow)
                    {
                        // Halen kilitli
                        return (true, lockUntil, attempts);
                    }
                    else
                    {
                        // Kilit süresi DOLDU: FailedAttempts ve LockoutUntil'i sıfırla
                        using (var resetCmd = conn.CreateCommand())
                        {
                            resetCmd.CommandText = "UPDATE Users SET FailedAttempts = 0, LockoutUntil = NULL WHERE Id = @id";
                            resetCmd.Parameters.AddWithValue("@id", id);
                            resetCmd.ExecuteNonQuery();
                        }
                        return (false, null, 0);
                    }
                }

                return (false, null, attempts);
            }
        }

        // Hatalı giriş kaydeder; deneme sınırına ulaşıldıysa kilidi devreye alır.
        // Dönen değer: yeni deneme sayısı.
        public static int RecordFailedAttempt(string username, int maxAttempts = 5, int lockMinutes = 5)
        {
            if (string.IsNullOrWhiteSpace(username)) return 0;

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Id, FailedAttempts FROM Users WHERE LOWER(Username) = LOWER(@u) AND IsActive = 1";
                    cmd.Parameters.AddWithValue("@u", username.Trim());
                    long id = -1;
                    int attempts = 0;
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return 0;
                        id       = r.GetInt64(0);
                        attempts = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                    }

                    int newAttempts = attempts + 1;
                    string lockUntilVal = null;
                    if (newAttempts >= maxAttempts)
                    {
                        lockUntilVal = DateTime.UtcNow.AddMinutes(lockMinutes).ToString("o", CultureInfo.InvariantCulture);
                    }

                    using (var upd = conn.CreateCommand())
                    {
                        upd.CommandText = "UPDATE Users SET FailedAttempts = @a, LockoutUntil = @lu WHERE Id = @id";
                        upd.Parameters.AddWithValue("@a",  newAttempts);
                        upd.Parameters.AddWithValue("@lu", (object)lockUntilVal ?? DBNull.Value);
                        upd.Parameters.AddWithValue("@id", id);
                        upd.ExecuteNonQuery();
                    }
                    return newAttempts;
                }
            }
        }

        // Başarılı girişte veya admin sıfırladığında çağrılır.
        public static void ResetFailedAttempts(long userId)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Users SET FailedAttempts = 0, LockoutUntil = NULL WHERE Id = @id";
                cmd.Parameters.AddWithValue("@id", userId);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        // Admin: belirli kullanıcının kilidini elle kaldırır ve security.log'a kaydeder.
        public static void UnlockUser(long targetUserId, string targetUsername, string performedByAdmin)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Users SET FailedAttempts = 0, LockoutUntil = NULL WHERE Id = @id";
                cmd.Parameters.AddWithValue("@id", targetUserId);
                conn.Open();
                cmd.ExecuteNonQuery();
            }

            Program.AppendSecurityLog($"Kullanıcı kilidi kaldırıldı. Hedef: '{targetUsername}' (ID: {targetUserId}), Yönetici: '{performedByAdmin}'");
        }

        // Admin paneli için: kilitli kullanıcıları listeler.
        public static System.Collections.Generic.List<(long Id, string Username, int Attempts, DateTime? LockoutUntil)> GetLockedUsers()
        {
            var list = new System.Collections.Generic.List<(long, string, int, DateTime?)>();
            using (var conn = GetConnection())
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Id, Username, FailedAttempts, LockoutUntil FROM Users WHERE LockoutUntil IS NOT NULL ORDER BY LockoutUntil DESC";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            string rawUntil = r.IsDBNull(3) ? null : r.GetString(3);
                            DateTime? until = null;
                            if (!string.IsNullOrEmpty(rawUntil) &&
                                DateTime.TryParse(rawUntil, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                            {
                                var utc = dt.ToUniversalTime();
                                if (utc > DateTime.UtcNow)
                                {
                                    until = utc;
                                    list.Add((r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? 0 : r.GetInt32(2), until));
                                }
                            }
                        }
                    }
                }
            }
            return list;
        }

        public static long CreateAdminUser(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("Kullanıcı adı boş bırakılamaz.");

            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                throw new ArgumentException("Şifre en az 8 karakter olmalıdır.");

            var hash = Security.HashPassword(password);
            using (var conn = GetConnection())
            {
                conn.Open();
                using (var ins = conn.CreateCommand())
                {
                    ins.CommandText = "INSERT INTO Users(Username, PasswordHash, Role, IsActive, CreatedAt) VALUES(@u, @h, 'Admin', 1, @dt); SELECT last_insert_rowid();";
                    ins.Parameters.AddWithValue("@u", username.Trim());
                    ins.Parameters.AddWithValue("@h", hash);
                    ins.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                    return Convert.ToInt64(ins.ExecuteScalar());
                }
            }
        }

        public static (long Id, string Role, string StoredHash)? AuthenticateUser(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return null;
            using (var conn = GetConnection())
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Id, PasswordHash, Role FROM Users WHERE LOWER(Username) = LOWER(@u) AND IsActive = 1";
                    cmd.Parameters.AddWithValue("@u", username.Trim());
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read())
                        {
                            // Kullanıcı yoksa bile aynı sürede sahte hash doğrulama çalıştır
                            Security.DummyVerify(password);
                            return null;
                        }
                        long id       = r.GetInt64(0);
                        string hash   = r.GetString(1);
                        string role   = r.GetString(2);
                        if (Security.VerifyPassword(password, hash))
                        {
                            return (id, role, hash);
                        }
                        return null;
                    }
                }
            }
        }

        public static bool VerifyUserPassword(long userId, string password)
        {
            if (string.IsNullOrWhiteSpace(password)) return false;

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT PasswordHash FROM Users WHERE Id = @id AND IsActive = 1";
                    cmd.Parameters.AddWithValue("@id", userId);
                    var o = cmd.ExecuteScalar();
                    if (o == null || o == DBNull.Value) return false;
                    return Security.VerifyPassword(password, o.ToString());
                }
            }
        }

        public static bool VerifyCurrentPassword(long? userId, string username, string password)
        {
            if (string.IsNullOrWhiteSpace(password)) return false;

            if (userId.HasValue)
            {
                if (VerifyUserPassword(userId.Value, password))
                    return true;
            }

            if (!string.IsNullOrWhiteSpace(username))
            {
                var auth = AuthenticateUser(username, password);
                if (auth.HasValue)
                    return true;
            }

            return false;
        }

        // Sessiz rehash: giriş başarılıysa ve hash eski iterasyonla üretildiyse güncelleştir.
        // Şifre loglanmaz; hata giriş akışını kesmez.
        public static void RehashPassword(long userId, string password)
        {
            try
            {
                var newHash = Security.HashPassword(password);
                using (var conn = GetConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE Users SET PasswordHash = @h WHERE Id = @id";
                    cmd.Parameters.AddWithValue("@h", newHash);
                    cmd.Parameters.AddWithValue("@id", userId);
                    conn.Open();
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                // Şifre loglanmadan sadece istisna mesajı yazılır
                Program.AppendErrorLog("[Rehash] Kullanıcı " + userId + ": " + ex.Message);
            }
        }


        public static void UpdatePassword(long userId, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(newPassword)) throw new ArgumentException("Şifre boş olamaz.");
            if (newPassword.Length < 8) throw new ArgumentException("Şifre en az 8 karakter olmalıdır.");
            var hash = Security.HashPassword(newPassword);
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Users SET PasswordHash = @h WHERE Id = @id";
                cmd.Parameters.AddWithValue("@h", hash);
                cmd.Parameters.AddWithValue("@id", userId);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        public static void UpdateUsername(long userId, string newUsername)
        {
            if (string.IsNullOrWhiteSpace(newUsername)) throw new ArgumentException("Kullanıcı adı boş olamaz.");
            using (var conn = GetConnection())
            {
                conn.Open();
                // Aynı kullanıcı adının başka birisi tarafından kullanılıp kullanılmadığını kontrol et
                using (var chk = conn.CreateCommand())
                {
                    chk.CommandText = "SELECT COUNT(1) FROM Users WHERE LOWER(Username) = LOWER(@u) AND Id != @id";
                    chk.Parameters.AddWithValue("@u", newUsername);
                    chk.Parameters.AddWithValue("@id", userId);
                    long cnt = Convert.ToInt64(chk.ExecuteScalar() ?? 0L);
                    if (cnt > 0) throw new InvalidOperationException("Bu kullanıcı adı zaten başka biri tarafından kullanılıyor.");
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE Users SET Username = @u WHERE Id = @id";
                    cmd.Parameters.AddWithValue("@u", newUsername);
                    cmd.Parameters.AddWithValue("@id", userId);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static void BackupDatabase()
        {
            try
            {
                string dataDir = AppDomain.CurrentDomain.GetData("DataDirectory") as string;
                if (string.IsNullOrWhiteSpace(dataDir)) return;
                
                string dbPath = System.IO.Path.Combine(dataDir, "warehouse.db");
                if (!System.IO.File.Exists(dbPath)) return;

                string docsFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string backupFolder = System.IO.Path.Combine(docsFolder, "BarcodedWarehouse_Backups");
                
                if (!System.IO.Directory.Exists(backupFolder))
                {
                    System.IO.Directory.CreateDirectory(backupFolder);
                }

                string backupFileName = $"warehouse_backup_{DateTime.Now:yyyyMMdd_HHmmss}.db";
                string backupFilePath = System.IO.Path.Combine(backupFolder, backupFileName);

                System.IO.File.Copy(dbPath, backupFilePath, true);
            }
            catch (Exception)
            {
                // Sessizce yoksay veya logla
            }
        }

        public static void ResetAllData()
        {
            // 1. İşlem öncesi otomatik yedek al
            BackupDatabase();

            // 2. Tüm operasyonel verileri temizle
            using (var conn = GetConnection())
            {
                conn.Open();

                using (var pragma = conn.CreateCommand())
                {
                    pragma.CommandText = "PRAGMA foreign_keys = OFF;";
                    pragma.ExecuteNonQuery();
                }

                using (var tx = conn.BeginTransaction())
                {
                    string[] tablesToClear = new[]
                    {
                        "SaleReturnItems",
                        "SaleReturns",
                        "CustomerCollections",
                        "CustomerTransactions",
                        "Payments",
                        "SaleItems",
                        "Sales",
                        "Customers",
                        "StockMovements",
                        "QuoteItems",
                        "Quotes",
                        "Products",
                        "Categories",
                        "Logs"
                    };

                    foreach (var table in tablesToClear)
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = $"DELETE FROM {table};";
                            try { cmd.ExecuteNonQuery(); } catch { }
                        }
                    }

                    // Temizlenen tabloların ID sayaçlarını sıfırla
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "DELETE FROM sqlite_sequence WHERE name != 'Users';";
                        try { cmd.ExecuteNonQuery(); } catch { }
                    }

                    // Varsayılan kategorileri tekrar ekle
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = @"
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('İşlemci (CPU)', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Ekran Kartı (GPU)', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Anakart', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('RAM (Bellek)', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Depolama (SSD & HDD)', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Kasa & Güç Kaynağı (PSU)', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Soğutma & Fan', datetime('now'));
                            INSERT INTO Categories (Name, CreatedAt) VALUES ('Monitör & Çevre Birimleri', datetime('now'));
                        ";
                        try { cmd.ExecuteNonQuery(); } catch { }
                    }

                    // Fabrika sıfırlaması yapıldığını kaydet (başlangıç verisinin tekrar otomatik yüklenmesini engeller)
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "INSERT INTO Logs (Level, Action, Details, UserId, Timestamp) VALUES ('INFO', 'FACTORY_RESET', 'Tüm operasyonel veriler kullanıcı tarafından sıfırlandı.', @uid, @ts);";
                        cmd.Parameters.AddWithValue("@uid", Session.UserId.HasValue ? (object)Session.UserId.Value : DBNull.Value);
                        cmd.Parameters.AddWithValue("@ts", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                        try { cmd.ExecuteNonQuery(); } catch { }
                    }

                    tx.Commit();
                }

                using (var pragma = conn.CreateCommand())
                {
                    pragma.CommandText = "PRAGMA foreign_keys = ON;";
                    pragma.ExecuteNonQuery();
                }
            }

            NotifyDataChanged();
        }

        public static DataTable GetProducts()
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Barcode, Name, UnitPrice, StockQty FROM Products WHERE IsActive = 1 ORDER BY Name";
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static void InsertProduct(string barcode, string name, decimal unitPrice)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO Products(Barcode, Name, UnitPrice) VALUES(@b,@n,@p)";
                cmd.Parameters.AddWithValue("@b", barcode);
                cmd.Parameters.AddWithValue("@n", name);
                cmd.Parameters.AddWithValue("@p", Convert.ToDecimal(unitPrice, CultureInfo.InvariantCulture));
                conn.Open();
                cmd.ExecuteNonQuery();
            }
            NotifyDataChanged();
        }

        public static bool ProductExists(string barcode)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(1) FROM Products WHERE Barcode = @b AND IsActive = 1";
                cmd.Parameters.AddWithValue("@b", barcode);
                conn.Open();
                var count = Convert.ToInt32(cmd.ExecuteScalar());
                return count > 0;
            }
        }

        private static (long Id, string Barcode, string Name, decimal UnitPrice) GetProductByBarcode(SQLiteConnection conn, string barcode, SQLiteTransaction tx = null)
        {
            using (var cmd = conn.CreateCommand())
            {
                if (tx != null) cmd.Transaction = tx;
                cmd.CommandText = "SELECT Id, Barcode, Name, UnitPrice FROM Products WHERE Barcode = @b AND IsActive = 1";
                cmd.Parameters.AddWithValue("@b", barcode);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read())
                    {
                        throw new InvalidOperationException("Ürün bulunamadı: " + barcode);
                    }

                    return (r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetDecimal(3));
                }
            }
        }

        public static DataTable GetMovements()
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT CreatedAt AS Date, BarcodeSnapshot AS Barcode, Type, Quantity
FROM StockMovements
ORDER BY datetime(CreatedAt) DESC;";
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static void InsertMovement(string barcode, decimal quantity, string type, DateTime date)
        {
            if (quantity <= 0)
            {
                throw new ArgumentException("Miktar 0'dan büyük olmalıdır.", nameof(quantity));
            }

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    try
                    {
                        var product = GetProductByBarcode(conn, barcode, tx);

                        bool isExit = string.Equals(type, "Çıkış", StringComparison.OrdinalIgnoreCase);

                        if (isExit)
                        {
                            decimal currentStock;
                            using (var cmdStock = conn.CreateCommand())
                            {
                                cmdStock.Transaction = tx;
                                cmdStock.CommandText = "SELECT StockQty FROM Products WHERE Id = @pid";
                                cmdStock.Parameters.AddWithValue("@pid", product.Id);
                                currentStock = Convert.ToDecimal(cmdStock.ExecuteScalar() ?? 0);
                            }

                            if (currentStock < quantity)
                            {
                                throw new InvalidOperationException($"Yetersiz stok: {product.Name} (Mevcut: {currentStock:N2}, Çıkış: {quantity:N2})");
                            }
                        }

                        decimal signedQty = isExit ? -quantity : quantity;

                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, @t, NULL, 'Manual', NULL, @dt, NULL);";
                            cmd.Parameters.AddWithValue("@pid", product.Id);
                            cmd.Parameters.AddWithValue("@b", product.Barcode);
                            cmd.Parameters.AddWithValue("@q", signedQty);
                            cmd.Parameters.AddWithValue("@t", type);
                            cmd.Parameters.AddWithValue("@dt", date.ToString("s", CultureInfo.InvariantCulture));
                            cmd.ExecuteNonQuery();
                        }

                        using (var cmd2 = conn.CreateCommand())
                        {
                            cmd2.Transaction = tx;
                            cmd2.CommandText = "UPDATE Products SET StockQty = StockQty + @dq WHERE Id = @pid";
                            cmd2.Parameters.AddWithValue("@dq", signedQty);
                            cmd2.Parameters.AddWithValue("@pid", product.Id);
                            cmd2.ExecuteNonQuery();
                        }

                        tx.Commit();
                        NotifyDataChanged();
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        public sealed class SaleItemInput
        {
            public long ProductId { get; set; }
            public string BarcodeSnapshot { get; set; }
            public string NameSnapshot { get; set; }
            public string UnitSnapshot { get; set; } = "Adet";
            public decimal UnitPrice { get; set; }
            public decimal Quantity { get; set; }
        }

        public static bool TryGetProductForSale(string barcode, out long productId, out string name, out decimal unitPrice, out decimal stockQty, out string unit)
        {
            productId = 0;
            name = null;
            unitPrice = 0;
            stockQty = 0;
            unit = "Adet";

            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = "SELECT Id, Name, UnitPrice, StockQty, IFNULL(Unit, 'Adet') FROM Products WHERE Barcode = @b AND IsActive = 1";
                cmd.Parameters.AddWithValue("@b", barcode);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) return false;
                    productId = r.GetInt64(0);
                    name = r.GetString(1);
                    unitPrice = r.GetDecimal(2);
                    stockQty = Convert.ToDecimal(r.GetValue(3));
                    unit = r.IsDBNull(4) ? "Adet" : r.GetString(4);
                    return true;
                }
            }
        }

        public static long CreateSale(
            string saleNo,
            long? customerId,
            IReadOnlyList<SaleItemInput> items,
            decimal discountTotal,
            IReadOnlyList<(string Method, decimal Amount)> payments,
            long createdByUserId)
        {
            if (string.IsNullOrWhiteSpace(saleNo)) throw new ArgumentException("SaleNo zorunludur.", nameof(saleNo));
            if (items == null || items.Count == 0) throw new ArgumentException("Satış kalemi zorunludur.", nameof(items));
            if (payments == null || payments.Count == 0) throw new ArgumentException("Ödeme zorunludur.", nameof(payments));

            decimal subtotal = 0;
            foreach (var it in items)
            {
                if (it.Quantity <= 0) throw new InvalidOperationException("Miktar 0 olamaz.");
                if (it.UnitPrice < 0) throw new InvalidOperationException("Fiyat 0'dan küçük olamaz.");
                subtotal += it.UnitPrice * it.Quantity;
            }

            if (discountTotal < 0) discountTotal = 0;
            if (discountTotal > subtotal) discountTotal = subtotal;
            decimal grandTotal = subtotal - discountTotal;

            decimal paid = 0;
            foreach (var p in payments)
            {
                if (p.Amount <= 0) continue;
                paid += p.Amount;
            }

            if (!customerId.HasValue)
            {
                if (Math.Abs(paid - grandTotal) > 0.01m)
                {
                    throw new InvalidOperationException("Ödeme toplamı genel toplam ile aynı olmalıdır.");
                }
            }
            else
            {
                if (paid - grandTotal > 0.01m)
                {
                    throw new InvalidOperationException("Ödeme toplamı genel toplamı aşamaz (veresiye).");
                }
            }

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    try
                    {
                        long saleId;
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = @"
INSERT INTO Sales(SaleNo, CustomerId, Subtotal, DiscountTotal, GrandTotal, Status, CreatedAt, CreatedByUserId)
VALUES(@no, @cid, @sub, @disc, @grand, 'Completed', @dt, @uid);
SELECT last_insert_rowid();";
                            cmd.Parameters.AddWithValue("@no", saleNo);
                            cmd.Parameters.AddWithValue("@cid", customerId.HasValue ? (object)customerId.Value : DBNull.Value);
                            cmd.Parameters.AddWithValue("@sub", subtotal);
                            cmd.Parameters.AddWithValue("@disc", discountTotal);
                            cmd.Parameters.AddWithValue("@grand", grandTotal);
                            cmd.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                            cmd.Parameters.AddWithValue("@uid", createdByUserId);
                            saleId = (long)(cmd.ExecuteScalar() ?? 0L);
                        }

                        foreach (var it in items)
                        {
                            // stock check
                            decimal currentStock;
                            using (var cmdStock = conn.CreateCommand())
                            {
                                cmdStock.Transaction = tx;
                                cmdStock.CommandText = "SELECT StockQty FROM Products WHERE Id = @pid";
                                cmdStock.Parameters.AddWithValue("@pid", it.ProductId);
                                currentStock = Convert.ToDecimal(cmdStock.ExecuteScalar() ?? 0);
                            }

                            if (currentStock < it.Quantity)
                            {
                                throw new InvalidOperationException($"Yetersiz stok: {it.BarcodeSnapshot} (Mevcut: {currentStock:N2})");
                            }

                            using (var cmdItem = conn.CreateCommand())
                            {
                                cmdItem.Transaction = tx;
                                cmdItem.CommandText = @"
INSERT INTO SaleItems(SaleId, ProductId, BarcodeSnapshot, NameSnapshot, UnitSnapshot, UnitPrice, Quantity, LineTotal)
VALUES(@sid, @pid, @b, @n, @u, @p, @q, @lt);";
                                cmdItem.Parameters.AddWithValue("@sid", saleId);
                                cmdItem.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdItem.Parameters.AddWithValue("@b", it.BarcodeSnapshot);
                                cmdItem.Parameters.AddWithValue("@n", it.NameSnapshot);
                                cmdItem.Parameters.AddWithValue("@u", string.IsNullOrEmpty(it.UnitSnapshot) ? "Adet" : it.UnitSnapshot);
                                cmdItem.Parameters.AddWithValue("@p", it.UnitPrice);
                                cmdItem.Parameters.AddWithValue("@q", it.Quantity);
                                cmdItem.Parameters.AddWithValue("@lt", it.UnitPrice * it.Quantity);
                                cmdItem.ExecuteNonQuery();
                            }

                            using (var cmdUpd = conn.CreateCommand())
                            {
                                cmdUpd.Transaction = tx;
                                cmdUpd.CommandText = "UPDATE Products SET StockQty = StockQty - @q WHERE Id = @pid";
                                cmdUpd.Parameters.AddWithValue("@q", it.Quantity);
                                cmdUpd.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdUpd.ExecuteNonQuery();
                            }

                            using (var cmdMv = conn.CreateCommand())
                            {
                                cmdMv.Transaction = tx;
                                cmdMv.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, 'Çıkış', 'Sale', 'Sale', @rid, @dt, @uid);";
                                cmdMv.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdMv.Parameters.AddWithValue("@b", it.BarcodeSnapshot);
                                cmdMv.Parameters.AddWithValue("@q", -it.Quantity);
                                cmdMv.Parameters.AddWithValue("@rid", saleId);
                                cmdMv.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                cmdMv.Parameters.AddWithValue("@uid", createdByUserId);
                                cmdMv.ExecuteNonQuery();
                            }
                        }

                        foreach (var p in payments)
                        {
                            if (p.Amount <= 0) continue;
                            using (var cmdPay = conn.CreateCommand())
                            {
                                cmdPay.Transaction = tx;
                                cmdPay.CommandText = "INSERT INTO Payments(SaleId, Method, Amount, CreatedAt) VALUES(@sid,@m,@a,@dt)";
                                cmdPay.Parameters.AddWithValue("@sid", saleId);
                                cmdPay.Parameters.AddWithValue("@m", p.Method);
                                cmdPay.Parameters.AddWithValue("@a", p.Amount);
                                cmdPay.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                cmdPay.ExecuteNonQuery();
                            }
                        }

                        // Customer balance (veresiye)
                        if (customerId.HasValue)
                        {
                            var due = grandTotal - paid;
                            if (due > 0.01m)
                            {
                                InsertCustomerTransaction(conn, tx, customerId.Value, "Sale", saleId, due);
                            }
                        }

                        tx.Commit();
                        NotifyDataChanged();
                        return saleId;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        private static void InsertCustomerTransaction(SQLiteConnection conn, SQLiteTransaction tx, long customerId, string refType, long refId, decimal Amount)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO CustomerTransactions(CustomerId, RefType, RefId, Amount, CreatedAt) VALUES(@c,@t,@r,@a,@dt)";
                cmd.Parameters.AddWithValue("@c", customerId);
                cmd.Parameters.AddWithValue("@t", refType);
                cmd.Parameters.AddWithValue("@r", refId);
                cmd.Parameters.AddWithValue("@a", Amount);
                cmd.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                cmd.ExecuteNonQuery();
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE Customers SET Balance = Balance + @a WHERE Id = @c";
                cmd.Parameters.AddWithValue("@a", Amount);
                cmd.Parameters.AddWithValue("@c", customerId);
                cmd.ExecuteNonQuery();
            }
        }

        public static DataTable GetCustomers()
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = "SELECT Id, Name, Phone, Email, Balance FROM Customers ORDER BY Name";
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static void DeleteCustomer(long id)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Customers SET IsActive = 0 WHERE Id = @id";
                cmd.Parameters.AddWithValue("@id", id);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
            NotifyDataChanged();
        }

        public static void DeleteProduct(string barcode)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Products SET IsActive = 0 WHERE Barcode = @b";
                cmd.Parameters.AddWithValue("@b", barcode);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
            NotifyDataChanged();
        }

        public static long InsertCustomer(string name, string phone, string email)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
INSERT INTO Customers(Name, Phone, Email, Balance, CreatedAt)
VALUES(@n,@p,@e,0,@dt);
SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@n", name);
                cmd.Parameters.AddWithValue("@p", string.IsNullOrWhiteSpace(phone) ? (object)DBNull.Value : phone);
                cmd.Parameters.AddWithValue("@e", string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email);
                cmd.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                long id = (long)(cmd.ExecuteScalar() ?? 0L);
                NotifyDataChanged();
                return id;
            }
        }

        public static void AddCollection(long customerId, string method, decimal amount, long createdByUserId)
        {
            if (amount <= 0) throw new InvalidOperationException("Tutar 0 olamaz.");

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    long collectionId;
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = @"
INSERT INTO CustomerCollections(CustomerId, Method, Amount, CreatedAt, CreatedByUserId)
VALUES(@c,@m,@a,@dt,@u);
SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@c", customerId);
                        cmd.Parameters.AddWithValue("@m", method);
                        cmd.Parameters.AddWithValue("@a", amount);
                        cmd.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@u", createdByUserId);
                        collectionId = (long)(cmd.ExecuteScalar() ?? 0L);
                    }

                    // Collection reduces balance (negative transaction)
                    InsertCustomerTransaction(conn, tx, customerId, "Collection", collectionId, -amount);

                    tx.Commit();
                }
            }
        }

        public sealed class ReturnItemInput
        {
            public long SaleItemId { get; set; }
            public long ProductId { get; set; }
            public string BarcodeSnapshot { get; set; }
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
        }

        public static DataTable GetSaleItemsForReturn(string saleNo)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
SELECT 
  s.Id AS SaleId,
  si.Id AS SaleItemId,
  si.ProductId,
  si.BarcodeSnapshot AS Barcode,
  si.NameSnapshot AS Name,
  si.UnitPrice,
  si.Quantity AS SoldQty,
  IFNULL((SELECT SUM(ri.Quantity) FROM SaleReturnItems ri 
          JOIN SaleReturns r ON r.Id = ri.SaleReturnId
          WHERE r.SaleId = s.Id AND ri.SaleItemId = si.Id), 0) AS ReturnedQty
FROM Sales s
JOIN SaleItems si ON si.SaleId = s.Id
WHERE s.SaleNo = @no AND s.Status = 'Completed'
ORDER BY si.Id;";
                cmd.Parameters.AddWithValue("@no", saleNo);
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static long CreateReturn(string saleNo, string returnNo, IReadOnlyList<ReturnItemInput> items, long createdByUserId)
        {
            if (string.IsNullOrWhiteSpace(saleNo)) throw new ArgumentException("SaleNo zorunludur.", nameof(saleNo));
            if (string.IsNullOrWhiteSpace(returnNo)) throw new ArgumentException("ReturnNo zorunludur.", nameof(returnNo));
            if (items == null || items.Count == 0) throw new ArgumentException("İade kalemi zorunludur.", nameof(items));

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    try
                    {
                        long saleId;
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = "SELECT Id FROM Sales WHERE SaleNo = @no AND Status = 'Completed'";
                            cmd.Parameters.AddWithValue("@no", saleNo);
                            var o = cmd.ExecuteScalar();
                            if (o == null) throw new InvalidOperationException("Satış bulunamadı veya iade edilemez durumda.");
                            saleId = Convert.ToInt64(o);
                        }

                        // Validate max return qty per sale item
                        foreach (var it in items)
                        {
                            if (it.Quantity <= 0) throw new InvalidOperationException("İade adedi 0 olamaz.");

                            int soldQty;
                            using (var cmdSold = conn.CreateCommand())
                            {
                                cmdSold.Transaction = tx;
                                cmdSold.CommandText = "SELECT Quantity FROM SaleItems WHERE Id = @id AND SaleId = @sid";
                                cmdSold.Parameters.AddWithValue("@id", it.SaleItemId);
                                cmdSold.Parameters.AddWithValue("@sid", saleId);
                                soldQty = Convert.ToInt32(cmdSold.ExecuteScalar());
                            }

                            int alreadyReturned;
                            using (var cmdRet = conn.CreateCommand())
                            {
                                cmdRet.Transaction = tx;
                                cmdRet.CommandText = @"
SELECT IFNULL(SUM(ri.Quantity),0)
FROM SaleReturnItems ri
JOIN SaleReturns r ON r.Id = ri.SaleReturnId
WHERE r.SaleId = @sid AND ri.SaleItemId = @si;";
                                cmdRet.Parameters.AddWithValue("@sid", saleId);
                                cmdRet.Parameters.AddWithValue("@si", it.SaleItemId);
                                alreadyReturned = Convert.ToInt32(cmdRet.ExecuteScalar());
                            }

                            if (alreadyReturned + it.Quantity > soldQty)
                            {
                                throw new InvalidOperationException("İade adedi satılan adedi aşamaz.");
                            }
                        }

                        decimal total = 0;
                        foreach (var it in items) total += it.UnitPrice * it.Quantity;

                        long returnId;
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = @"
INSERT INTO SaleReturns(SaleId, ReturnNo, Total, CreatedAt, CreatedByUserId)
VALUES(@sid, @no, @tot, @dt, @uid);
SELECT last_insert_rowid();";
                            cmd.Parameters.AddWithValue("@sid", saleId);
                            cmd.Parameters.AddWithValue("@no", returnNo);
                            cmd.Parameters.AddWithValue("@tot", total);
                            cmd.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                            cmd.Parameters.AddWithValue("@uid", createdByUserId);
                            returnId = (long)(cmd.ExecuteScalar() ?? 0L);
                        }

                        foreach (var it in items)
                        {
                            using (var cmdRi = conn.CreateCommand())
                            {
                                cmdRi.Transaction = tx;
                                cmdRi.CommandText = @"
INSERT INTO SaleReturnItems(SaleReturnId, SaleItemId, ProductId, Quantity, UnitPrice, LineTotal)
VALUES(@rid, @si, @pid, @q, @p, @lt);";
                                cmdRi.Parameters.AddWithValue("@rid", returnId);
                                cmdRi.Parameters.AddWithValue("@si", it.SaleItemId);
                                cmdRi.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdRi.Parameters.AddWithValue("@q", it.Quantity);
                                cmdRi.Parameters.AddWithValue("@p", it.UnitPrice);
                                cmdRi.Parameters.AddWithValue("@lt", it.UnitPrice * it.Quantity);
                                cmdRi.ExecuteNonQuery();
                            }

                            using (var cmdUpd = conn.CreateCommand())
                            {
                                cmdUpd.Transaction = tx;
                                cmdUpd.CommandText = "UPDATE Products SET StockQty = StockQty + @q WHERE Id = @pid";
                                cmdUpd.Parameters.AddWithValue("@q", it.Quantity);
                                cmdUpd.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdUpd.ExecuteNonQuery();
                            }

                            using (var cmdMv = conn.CreateCommand())
                            {
                                cmdMv.Transaction = tx;
                                cmdMv.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, 'Giriş', 'Return', 'Return', @ref, @dt, @uid);";
                                cmdMv.Parameters.AddWithValue("@pid", it.ProductId);
                                cmdMv.Parameters.AddWithValue("@b", it.BarcodeSnapshot);
                                cmdMv.Parameters.AddWithValue("@q", it.Quantity);
                                cmdMv.Parameters.AddWithValue("@ref", returnId);
                                cmdMv.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                cmdMv.Parameters.AddWithValue("@uid", createdByUserId);
                                cmdMv.ExecuteNonQuery();
                            }
                        }

                        // If fully returned, mark sale as Returned
                        using (var cmdStatus = conn.CreateCommand())
                        {
                            cmdStatus.Transaction = tx;
                            cmdStatus.CommandText = @"
UPDATE Sales
SET Status = CASE 
  WHEN NOT EXISTS (
    SELECT 1 FROM SaleItems si
    WHERE si.SaleId = @sid
      AND (si.Quantity > IFNULL((SELECT SUM(ri.Quantity) FROM SaleReturnItems ri
                                 JOIN SaleReturns r ON r.Id = ri.SaleReturnId
                                 WHERE r.SaleId = @sid AND ri.SaleItemId = si.Id),0))
  )
  THEN 'Returned'
  ELSE 'Completed'
END
WHERE Id = @sid;";
                            cmdStatus.Parameters.AddWithValue("@sid", saleId);
                            cmdStatus.ExecuteNonQuery();
                        }

                        tx.Commit();
                        NotifyDataChanged();
                        return returnId;
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Teklifi tek bir veritabanı transaction'ı içinde satışa dönüştürür.
        /// EF DbContext (WarehouseContext) ve Raw SQL aynı SQLite bağlantısını ve transaction'ını paylaşır.
        /// Stok kontrolü transaction içinde yapılır; yetersiz stok durumunda tüm işlemler geri alınır (Rollback).
        /// </summary>
        public static long ConvertQuoteToSale(long quoteId, string paymentMethod, long createdByUserId, out string generatedSaleNo)
        {
            generatedSaleNo = null;

            using (var conn = GetConnection())
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    try
                    {
                        using (var efContext = new DataAccess.WarehouseContext(conn, contextOwnsConnection: false))
                        {
                            efContext.Database.UseTransaction(tx);

                            var quote = efContext.Quotes.Include("QuoteItems").FirstOrDefault(q => q.Id == quoteId);
                            if (quote == null)
                            {
                                throw new InvalidOperationException($"Teklif bulunamadı (ID: {quoteId}).");
                            }

                            if (string.Equals(quote.Status, "Satışa Dönüştürüldü", StringComparison.OrdinalIgnoreCase))
                            {
                                throw new InvalidOperationException($"'{quote.QuoteNo}' numaralı teklif zaten daha önce satışa dönüştürülmüştür.");
                            }

                            if (quote.QuoteItems == null || quote.QuoteItems.Count == 0)
                            {
                                throw new InvalidOperationException("Teklifte satılacak ürün kalemi bulunmamaktadır.");
                            }

                            // 1. Stok Kontrolü (Transaction içinde)
                            foreach (var item in quote.QuoteItems)
                            {
                                if (item.Quantity <= 0)
                                {
                                    throw new InvalidOperationException($"Teklif kaleminde geçersiz miktar ({item.Quantity}): {item.ProductName}");
                                }

                                decimal currentStock;
                                using (var cmdStock = conn.CreateCommand())
                                {
                                    cmdStock.Transaction = tx;
                                    cmdStock.CommandText = "SELECT StockQty FROM Products WHERE Id = @pid AND IsActive = 1";
                                    cmdStock.Parameters.AddWithValue("@pid", item.ProductId);
                                    var scalar = cmdStock.ExecuteScalar();
                                    if (scalar == null || scalar == DBNull.Value)
                                    {
                                        throw new InvalidOperationException($"Ürün veritabanında aktif olarak bulunamadı: {item.ProductName} (Barkod: {item.Barcode})");
                                    }
                                    currentStock = Convert.ToDecimal(scalar);
                                }

                                if (currentStock < item.Quantity)
                                {
                                    throw new InvalidOperationException($"Yetersiz stok! Ürün: {item.ProductName} (Barkod: {item.Barcode}) - Mevcut Stok: {currentStock:N2}, Teklif Edilen: {item.Quantity:N2}. İşlem iptal edildi.");
                                }
                            }

                            // 2. Satış Numarası Üret ve Sales Tablosuna Ekle
                            string saleNo = "S-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + quote.Id;
                            generatedSaleNo = saleNo;

                            long saleId;
                            using (var cmdSale = conn.CreateCommand())
                            {
                                cmdSale.Transaction = tx;
                                cmdSale.CommandText = @"
INSERT INTO Sales(SaleNo, CustomerId, Subtotal, DiscountTotal, GrandTotal, Status, CreatedAt, CreatedByUserId)
VALUES(@no, @cid, @sub, @disc, @grand, 'Completed', @dt, @uid);
SELECT last_insert_rowid();";
                                cmdSale.Parameters.AddWithValue("@no", saleNo);
                                cmdSale.Parameters.AddWithValue("@cid", quote.CustomerId.HasValue ? (object)quote.CustomerId.Value : DBNull.Value);
                                cmdSale.Parameters.AddWithValue("@sub", quote.Subtotal);
                                cmdSale.Parameters.AddWithValue("@disc", quote.DiscountTotal);
                                cmdSale.Parameters.AddWithValue("@grand", quote.GrandTotal);
                                cmdSale.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                cmdSale.Parameters.AddWithValue("@uid", createdByUserId);
                                saleId = (long)(cmdSale.ExecuteScalar() ?? 0L);
                            }

                            // 3. Kalemleri Ekle, Stokları Düşür, Stok Hareketlerini Kaydet
                            foreach (var item in quote.QuoteItems)
                            {
                                using (var cmdItem = conn.CreateCommand())
                                {
                                    cmdItem.Transaction = tx;
                                    cmdItem.CommandText = @"
INSERT INTO SaleItems(SaleId, ProductId, BarcodeSnapshot, NameSnapshot, UnitSnapshot, UnitPrice, Quantity, LineTotal)
VALUES(@sid, @pid, @b, @n, @u, @p, @q, @lt);";
                                    cmdItem.Parameters.AddWithValue("@sid", saleId);
                                    cmdItem.Parameters.AddWithValue("@pid", item.ProductId);
                                    cmdItem.Parameters.AddWithValue("@b", item.Barcode ?? "");
                                    cmdItem.Parameters.AddWithValue("@n", item.ProductName ?? "");
                                    cmdItem.Parameters.AddWithValue("@u", string.IsNullOrEmpty(item.Unit) ? "Adet" : item.Unit);
                                    cmdItem.Parameters.AddWithValue("@p", item.UnitPrice);
                                    cmdItem.Parameters.AddWithValue("@q", item.Quantity);
                                    cmdItem.Parameters.AddWithValue("@lt", item.LineTotal);
                                    cmdItem.ExecuteNonQuery();
                                }

                                using (var cmdUpd = conn.CreateCommand())
                                {
                                    cmdUpd.Transaction = tx;
                                    cmdUpd.CommandText = "UPDATE Products SET StockQty = StockQty - @q WHERE Id = @pid";
                                    cmdUpd.Parameters.AddWithValue("@q", item.Quantity);
                                    cmdUpd.Parameters.AddWithValue("@pid", item.ProductId);
                                    cmdUpd.ExecuteNonQuery();
                                }

                                using (var cmdMv = conn.CreateCommand())
                                {
                                    cmdMv.Transaction = tx;
                                    cmdMv.CommandText = @"
INSERT INTO StockMovements(ProductId, BarcodeSnapshot, Quantity, Type, Reason, RefType, RefId, CreatedAt, CreatedByUserId)
VALUES(@pid, @b, @q, 'Çıkış', 'Teklif Satışı', 'Sale', @rid, @dt, @uid);";
                                    cmdMv.Parameters.AddWithValue("@pid", item.ProductId);
                                    cmdMv.Parameters.AddWithValue("@b", item.Barcode ?? "");
                                    cmdMv.Parameters.AddWithValue("@q", -item.Quantity);
                                    cmdMv.Parameters.AddWithValue("@rid", saleId);
                                    cmdMv.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                    cmdMv.Parameters.AddWithValue("@uid", createdByUserId);
                                    cmdMv.ExecuteNonQuery();
                                }
                            }

                            // 4. Ödeme / Cari Bakiye Kaydı
                            string method = string.IsNullOrWhiteSpace(paymentMethod) ? "Nakit" : paymentMethod.Trim();
                            if (method.Equals("Veresiye", StringComparison.OrdinalIgnoreCase) || method.Equals("Açık Hesap", StringComparison.OrdinalIgnoreCase))
                            {
                                if (quote.CustomerId.HasValue)
                                {
                                    InsertCustomerTransaction(conn, tx, quote.CustomerId.Value, "Sale", saleId, quote.GrandTotal);
                                }
                                else
                                {
                                    throw new InvalidOperationException("Müşteri seçilmemiş bir teklif veresiye olarak satılamaz. Lütfen önce geçerli bir müşteri tanımlayın.");
                                }
                            }
                            else
                            {
                                using (var cmdPay = conn.CreateCommand())
                                {
                                    cmdPay.Transaction = tx;
                                    cmdPay.CommandText = "INSERT INTO Payments(SaleId, Method, Amount, CreatedAt) VALUES(@sid, @m, @a, @dt)";
                                    cmdPay.Parameters.AddWithValue("@sid", saleId);
                                    cmdPay.Parameters.AddWithValue("@m", method);
                                    cmdPay.Parameters.AddWithValue("@a", quote.GrandTotal);
                                    cmdPay.Parameters.AddWithValue("@dt", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                                    cmdPay.ExecuteNonQuery();
                                }
                            }

                            // 5. Teklif Durumunu EF Üzerinden Güncelle
                            quote.Status = "Satışa Dönüştürüldü";
                            efContext.SaveChanges();

                            tx.Commit();
                            NotifyDataChanged();
                            return saleId;
                        }
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Ürünlerin mevcut StockQty değerleri ile StockMovements tablosundaki hareketlerin toplamını karşılaştırır.
        /// Uyumsuzluk olan ürünleri farklarıyla birlikte listeler.
        /// Asla otomatik düzeltme yapmaz, sadece raporlar.
        /// </summary>
        public static DataTable GetStockConsistencyReport(bool onlyDiscrepancies = true)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                string sql = @"
SELECT 
    p.Id AS ProductId,
    p.Barcode AS Barcode,
    p.Name AS ProductName,
    IFNULL(p.Unit, 'Adet') AS Unit,
    ROUND(p.StockQty, 3) AS CurrentStockQty,
    ROUND(IFNULL(SUM(sm.Quantity), 0), 3) AS TotalMovementQty,
    ROUND(p.StockQty - IFNULL(SUM(sm.Quantity), 0), 3) AS Difference
FROM Products p
LEFT JOIN StockMovements sm ON sm.ProductId = p.Id
WHERE p.IsActive = 1
GROUP BY p.Id, p.Barcode, p.Name, p.Unit, p.StockQty ";

                if (onlyDiscrepancies)
                {
                    sql += "HAVING ROUND(ABS(p.StockQty - IFNULL(SUM(sm.Quantity), 0)), 4) > 0.0001 ";
                }

                sql += "ORDER BY ABS(p.StockQty - IFNULL(SUM(sm.Quantity), 0)) DESC, p.Name;";

                cmd.CommandText = sql;

                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static DataTable ReportDailySales(DateTime from, DateTime to)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
SELECT
  substr(CreatedAt, 1, 10) AS Day,
  COUNT(1) AS SaleCount,
  SUM(GrandTotal) AS Total
FROM Sales
WHERE Status IN ('Completed','Returned')
  AND datetime(CreatedAt) >= datetime(@from)
  AND datetime(CreatedAt) < datetime(@to)
GROUP BY substr(CreatedAt, 1, 10)
ORDER BY Day DESC;";
                cmd.Parameters.AddWithValue("@from", from.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@to", to.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture));
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static DataTable ReportProductSales(DateTime from, DateTime to)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
SELECT
  si.BarcodeSnapshot AS Barcode,
  si.NameSnapshot AS Name,
  SUM(si.Quantity) AS Qty,
  SUM(si.LineTotal) AS Total
FROM SaleItems si
JOIN Sales s ON s.Id = si.SaleId
WHERE s.Status = 'Completed'
  AND datetime(s.CreatedAt) >= datetime(@from)
  AND datetime(s.CreatedAt) < datetime(@to)
GROUP BY si.BarcodeSnapshot, si.NameSnapshot
ORDER BY Total DESC;";
                cmd.Parameters.AddWithValue("@from", from.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@to", to.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture));
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static DataTable ReportLowStock(int threshold)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = @"
SELECT Barcode, Name, StockQty
FROM Products
WHERE IsActive = 1 AND StockQty <= @t
ORDER BY StockQty ASC, Name;";
                cmd.Parameters.AddWithValue("@t", threshold);
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static DataTable ReportCustomerBalances()
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                conn.Open();
                cmd.CommandText = "SELECT Name, Phone, Email, Balance FROM Customers WHERE IsActive = 1 ORDER BY Balance DESC, Name";
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }

        public static decimal GetTotalPendingBalance()
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT SUM(Balance) FROM Customers WHERE IsActive = 1";
                conn.Open();
                var result = cmd.ExecuteScalar();
                return result == DBNull.Value ? 0 : Convert.ToDecimal(result);
            }
        }

        public static DataTable GetTopSellingProducts(int limit)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT p.Name, SUM(si.Quantity) as TotalQty 
FROM SaleItems si
JOIN Products p ON si.ProductId = p.Id
GROUP BY p.Id, p.Name
ORDER BY TotalQty DESC
LIMIT @limit";
                cmd.Parameters.AddWithValue("@limit", limit);
                conn.Open();
                using (var da = new SQLiteDataAdapter(cmd))
                {
                    var dt = new DataTable();
                    da.Fill(dt);
                    return dt;
                }
            }
        }
    }
}





