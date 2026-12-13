using BenchmarkDotNet.Attributes;
using Soenneker.Utils.PooledStringBuilders;

[MemoryDiagnoser]
public class AppendFormattingBenchmarks
{
    [Benchmark]
    public int SingleDigits()
    {
        using var builder = new PooledStringBuilder(stackalloc char[100]);
        for (int i = 0; i < 100; i++)
            builder.Append(i % 10);

        return CharacterBenchmarks.Consume(builder.AsSpan());
    }

    [Benchmark]
    public int LargerIntegers()
    {
        using var builder = new PooledStringBuilder(stackalloc char[1024]);
        for (int i = 0; i < 100; i++)
            builder.Append(123456789 + i);

        return CharacterBenchmarks.Consume(builder.AsSpan());
    }

    [Benchmark]
    public int FormatAcrossMultipleRentals()
    {
        using var builder = new PooledStringBuilder(128);
        builder.Append("D999");
        builder.Append('x', 124);
        builder.Append(123, builder.AsSpan()[..4]);
        return CharacterBenchmarks.Consume(builder.AsSpan());
    }
}
