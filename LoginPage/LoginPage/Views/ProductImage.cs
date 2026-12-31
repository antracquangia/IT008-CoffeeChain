using LoginPage.Models;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace LoginPage.Views;

public sealed class ProductImage : IValueConverter
{
    public object? Convert(object value, Type type, object parameter, CultureInfo culture)
    {
        if (value is not Product product) return null;
        if (product.Photo is { Length: > 0 })
        {
            try
            {
                using var stream = new MemoryStream(product.Photo);
                return Decode(stream);
            }
            catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or ArgumentException) { }
        }
        return product.Illustration is >= 1 and <= 8
            ? new BitmapImage(new Uri($"pack://application:,,,/Resources/Drinks/{product.Illustration}.png"))
            : null;
    }

    private static BitmapImage Decode(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 512;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static byte[] Read(string file)
    {
        using var input = File.OpenRead(file);
        if (input.Length is 0 or > 10485760) throw new InvalidDataException();
        var frame = BitmapFrame.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (frame.PixelWidth < 1 || frame.PixelHeight < 1 || (long)frame.PixelWidth * frame.PixelHeight > 50000000 ||
            frame.PixelHeight > frame.PixelWidth * 10) throw new InvalidDataException();
        input.Position = 0;
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(Decode(input)));
        using var output = new MemoryStream();
        png.Save(output);
        return output.ToArray();
    }

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
