// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Playwright;

namespace D365Tools.Browser.Images;

/// <summary>
/// Scales a PNG image down until it fits a byte budget. The browser does the scaling on a canvas of a blank page, so
/// no image library is needed.
/// </summary>
internal static class ImageFit
{
    /// <summary>The most scaling rounds.</summary>
    public const int MaxRounds = 6;

    /// <summary>Script that scales an image; argument <c>{ data, factor }</c> (Base64 PNG), result Base64 PNG.</summary>
    public const string Script = """
        async ({ data, factor }) => {
          const image = new Image();
          image.src = 'data:image/png;base64,' + data;
          await image.decode();
          const canvas = document.createElement('canvas');
          canvas.width = Math.max(1, Math.round(image.width * factor));
          canvas.height = Math.max(1, Math.round(image.height * factor));
          const context = canvas.getContext('2d');
          context.imageSmoothingQuality = 'high';
          context.drawImage(image, 0, 0, canvas.width, canvas.height);
          return canvas.toDataURL('image/png').substring('data:image/png;base64,'.length);
        }
        """;

    /// <summary>Returns the image, scaled down when it is larger than the budget.</summary>
    /// <param name="context">The browser context that opens the blank page.</param>
    /// <param name="png">The image.</param>
    /// <param name="budget">The largest size in bytes.</param>
    /// <returns>The image that fits and its size in pixels.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.ImageTooLarge"/>.</exception>
    public static async Task<(byte[] Png, int Width, int Height)> FitAsync(IBrowserContext context, byte[] png, int budget)
    {
        var (width, height) = PngImage.Size(png);
        if (png.Length <= budget)
        {
            return (png, width, height);
        }

        var page = await context.NewPageAsync();
        try
        {
            return await ScaleAsync(page, png, width, height, budget);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    private static async Task<(byte[] Png, int Width, int Height)> ScaleAsync(IPage page, byte[] png, int width, int height, int budget)
    {
        var data = Convert.ToBase64String(png);
        var factor = 1d;
        var scaled = png;
        for (var round = 0; round < MaxRounds; round++)
        {
            factor = PngImage.NextFactor(factor, scaled.Length, budget);
            if (!PngImage.Usable(width, height, factor))
            {
                break;
            }

            var argument = new Dictionary<string, object> { ["data"] = data, ["factor"] = factor };
            scaled = Convert.FromBase64String(await page.EvaluateAsync<string>(Script, argument));
            if (scaled.Length <= budget)
            {
                var (scaledWidth, scaledHeight) = PngImage.Size(scaled);
                return (scaled, scaledWidth, scaledHeight);
            }
        }

        throw new D365Exception(BrowserErrorKeys.ImageTooLarge, new TranslationArgument("bytes", budget));
    }
}
