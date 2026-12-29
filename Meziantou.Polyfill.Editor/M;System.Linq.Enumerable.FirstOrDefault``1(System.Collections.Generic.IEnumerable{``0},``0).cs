using System;
using System.Collections.Generic;

static partial class PolyfillExtensions
{
    public static TSource FirstOrDefault<TSource>(this IEnumerable<TSource> source, TSource defaultValue)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));

        foreach (var element in source)
        {
            return element;
        }

        return defaultValue;
    }
}
