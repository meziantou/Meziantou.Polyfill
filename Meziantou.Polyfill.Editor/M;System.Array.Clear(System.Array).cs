partial class PolyfillExtensions
{
    extension(System.Array)
    {
        public static void Clear(System.Array array)
        {
            if (array is null)
            {
                throw new System.ArgumentNullException(nameof(array));
            }

            // Use the lower bound of the first dimension to support arrays with non-zero lower bounds
            System.Array.Clear(array, array.GetLowerBound(0), array.Length);
        }
    }
}
