using System.Collections.Generic;
using System.Globalization;

namespace FotografGoruntuleyici
{
    /// <summary>UI language follows the Windows display language: Turkish on a Turkish system, English otherwise.</summary>
    internal static class L
    {
        static readonly bool turkish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

        static readonly Dictionary<string, string> tr = new Dictionary<string, string>
        {
            { "Fotoğraf Görüntüleyici", "Fotoğraf Görüntüleyici" },
            { "File", "Dosya" },
            { "Print", "Yazdır" },
            { "Print...", "Yazdır..." },
            { "Open with", "Birlikte aç" },
            { "Paint", "Paint" },
            { "Choose another app...", "Başka bir uygulama seç..." },
            { "Sharpen", "Keskinleştir" },
            { "Style", "Stil" },
            { "Slideshow", "Slayt gösterisi" },
            { "Stop slideshow", "Slayt gösterisini durdur" },
            { "Exit", "Çıkış" },
            { "Zoom", "Yakınlaştırma" },
            { "Zoom in", "Yakınlaştır" },
            { "Zoom out", "Uzaklaştır" },
            { "Fit to window", "Pencereye sığdır" },
            { "Actual size", "Gerçek boyut" },
            { "Previous", "Önceki" },
            { "Next", "Sonraki" },
            { "No printer is installed.", "Yüklü yazıcı yok." },
            { "Cannot print {0}", "{0} yazdırılamıyor" },
            { "Open...", "Aç..." },
            { "Copy", "Kopyala" },
            { "Open file location", "Dosya konumunu aç" },
            { "Rotate right", "Sağa döndür" },
            { "Rotate left", "Sola döndür" },
            { "Full screen", "Tam ekran" },
            { "Show info", "Bilgiyi göster" },
            { "Delete", "Sil" },
            { "Cancel", "İptal" },
            { "OK", "Tamam" },
            { "Drop an image here or press Ctrl+O", "Bir görüntüyü buraya bırakın veya Ctrl+O tuşuna basın" },
            { "No images in this folder", "Bu klasörde görüntü yok" },
            { "This file can't be opened:\r\n{0}", "Bu dosya açılamıyor:\r\n{0}" },
            { "Cannot find {0}", "{0} bulunamadı" },
            { "Move this file to the Recycle Bin?\r\n\r\n{0}", "Bu dosya Geri Dönüşüm Kutusu'na taşınsın mı?\r\n\r\n{0}" },
            { "Cannot delete {0}", "{0} silinemedi" },
            { "Images", "Görüntüler" },
            { "All files", "Tüm dosyalar" },
            { "Fotoğraf Görüntüleyici hit an unexpected error:\r\n\r\n", "Fotoğraf Görüntüleyici beklenmeyen bir hatayla karşılaştı:\r\n\r\n" },
            { "\r\n\r\nDetails were written to %APPDATA%\\FotografGoruntuleyici\\errors.log", "\r\n\r\nAyrıntılar %APPDATA%\\FotografGoruntuleyici\\errors.log dosyasına yazıldı." }
        };

        public static string T(string s)
        {
            if (!turkish) return s;
            string t;
            return tr.TryGetValue(s, out t) ? t : s;
        }
    }
}
