using System;
using System.Collections.Generic;

static partial class PolyfillExtensions
{
    public static TSource FirstOrDefault<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate, TSource defaultValue)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        if (predicate is null)
            throw new ArgumentNullException(nameof(predicate));

        foreach (var element in source)
        {
            if (predicate(element))
                return element;
        }

        return defaultValue;
    }
}
