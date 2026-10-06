using System;
using System.Globalization;

namespace Barcoded_Warehouse_Stock_Tracking.Business
{
    /// <summary>
    /// Para ve miktar alanları için merkezi yuvarlama, ayrıştırma ve biçimlendirme yardımcıları.
    /// Tüm projede dağınık Math.Round / double.TryParse çağrıları yerine bu sınıf kullanılmalıdır.
    /// </summary>
    public static class NumberHelper
    {
        // ─── Yuvarlama ────────────────────────────────────────────────────

        /// <summary>Para tutarını 2 ondalık basamağa yuvarlar (₺ kuruş hassasiyeti).</summary>
        public static decimal RoundCurrency(decimal amount)
        {
            return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>Miktarı belirtilen ondalık basamağa yuvarlar (varsayılan: 3 → gram/metre hassasiyeti).</summary>
        public static decimal RoundQuantity(decimal qty, int decimals = 3)
        {
            return Math.Round(qty, decimals, MidpointRounding.AwayFromZero);
        }

        /// <summary>Ağırlık / ölçü değerini belirtilen ondalık basamağa yuvarlar.</summary>
        public static double RoundMeasurement(double value, int decimals = 3)
        {
            return Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        }

        // ─── Ayrıştırma (Parse) ───────────────────────────────────────────

        /// <summary>
        /// Kullanıcı girdisini güvenli şekilde decimal'e dönüştürür.
        /// Virgül ve nokta karışıklığını otomatik çözer (ör: "19,99" ve "19.99" → 19.99m).
        /// </summary>
        public static decimal ParseDecimal(string text, decimal defaultValue = 0m)
        {
            if (string.IsNullOrWhiteSpace(text)) return defaultValue;

            // Virgülü noktaya çevir, sonra InvariantCulture ile ayrıştır
            string normalized = text.Trim().Replace(",", ".");
            if (decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal result))
            {
                return result;
            }
            return defaultValue;
        }

        /// <summary>
        /// Kullanıcı girdisini güvenli şekilde decimal'e dönüştürür (out parametreli versiyon).
        /// </summary>
        public static bool TryParseDecimal(string text, out decimal result)
        {
            result = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string normalized = text.Trim().Replace(",", ".");
            return decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        /// <summary>
        /// Kullanıcı girdisini güvenli şekilde double'a dönüştürür (MetalCalculator vb. fiziksel hesaplar için).
        /// </summary>
        public static bool TryParseDouble(string text, out double result)
        {
            result = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string normalized = text.Trim().Replace(",", ".");
            return double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        // ─── Biçimlendirme (Format) ───────────────────────────────────────

        /// <summary>Para tutarını "1.234,56 ₺" biçiminde formatlar (Türk formatı).</summary>
        public static string FormatCurrency(decimal amount)
        {
            return amount.ToString("N2", new CultureInfo("tr-TR")) + " ₺";
        }

        /// <summary>Para tutarını sade ondalık biçimde formatlar (ör: "19.99").</summary>
        public static string FormatCurrencyPlain(decimal amount)
        {
            return amount.ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>Miktarı gereksiz sıfırları atmadan formatlar (ör: "12.5", "100").</summary>
        public static string FormatQuantity(decimal qty)
        {
            return qty.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // ─── Dönüşüm Yardımcıları ────────────────────────────────────────

        /// <summary>
        /// SQLite'tan okunan object değerini güvenli şekilde decimal'e dönüştürür.
        /// null, DBNull ve farklı sayısal türleri (double, long, string) ele alır.
        /// </summary>
        public static decimal ToDecimal(object value, decimal defaultValue = 0m)
        {
            if (value == null || value == DBNull.Value) return defaultValue;

            if (value is decimal d) return d;
            if (value is double dbl) return (decimal)dbl;
            if (value is float f) return (decimal)f;
            if (value is long l) return l;
            if (value is int i) return i;

            try
            {
                return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return defaultValue;
            }
        }
    }
}
