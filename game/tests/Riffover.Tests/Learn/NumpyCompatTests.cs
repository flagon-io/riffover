using Riffover.Charts.Learn;

namespace Riffover.Tests.Learn;

/// <summary>Expected values below were produced by Python 3.15 / numpy 2.5.</summary>
public class NumpyCompatTests
{
    [Theory]
    [InlineData(2.675, 2.675, 2.675)]
    [InlineData(0.125, 0.125, 0.125)]
    [InlineData(1.0005, 1.0, 1.0)]
    [InlineData(86.1328125, 86.133, 86.133)]
    [InlineData(0.0285, 0.029, 0.028)] // the two rounds disagree here...
    [InlineData(-2.5005, -2.501, -2.5)] // ...and here...
    [InlineData(123.4565, 123.457, 123.456)] // ...and here
    [InlineData(7.0000005, 7.0, 7.0)]
    public void Round_to_3_matches_python_and_numpy(double x, double python, double numpy)
    {
        Assert.Equal(python, NumpyCompat.PyRound(x, 3));
        Assert.Equal(numpy, NumpyCompat.NpRound(x, 3));
    }

    [Fact]
    public void PyRound_other_digits()
    {
        Assert.Equal(2.67, NumpyCompat.PyRound(2.675, 2)); // 2.675 is just below 2.675 in binary
        Assert.Equal(117.45, NumpyCompat.PyRound(117.454999, 2));
        Assert.Equal(86.1328, NumpyCompat.PyRound(86.1328125, 4)); // exact tie: half to even
    }

    [Fact]
    public void Rint_is_half_to_even()
    {
        Assert.Equal(new[] { 0.0, 2.0, 2.0, -0.0, -2.0 }, new[] { 0.5, 1.5, 2.5, -0.5, -1.5 }.Select(NumpyCompat.Rint));
    }

    [Fact]
    public void Percentile_linear_interpolation()
    {
        double[] a = { 3.1, 1.2, 9.9, 4.4, 5.5, 2.2, 8.8 };
        Assert.Equal(1.2, NumpyCompat.Percentile(a, 0));
        Assert.Equal(1.8000000000000003, NumpyCompat.Percentile(a, 10));
        Assert.Equal(2.6500000000000004, NumpyCompat.Percentile(a, 25));
        Assert.Equal(4.010000000000001, NumpyCompat.Percentile(a, 45));
        Assert.Equal(4.4, NumpyCompat.Percentile(a, 50));
        Assert.Equal(9.24, NumpyCompat.Percentile(a, 90));
        Assert.Equal(9.867, NumpyCompat.Percentile(a, 99.5));
        Assert.Equal(9.9, NumpyCompat.Percentile(a, 100));
    }

    [Fact]
    public void Median_even_and_odd()
    {
        Assert.Equal(2.5, NumpyCompat.Median(new[] { 4.0, 1.0, 3.0, 2.0 }));
        Assert.Equal(3.0, NumpyCompat.Median(new[] { 5.0, 1.0, 3.0 }));
    }

    [Fact]
    public void Arange_fills_like_numpy()
    {
        Assert.Equal(new[] { 0.3, 0.16999999999999998, 0.03999999999999998, -0.09000000000000002 }, NumpyCompat.Arange(0.3, -0.13, -0.13));
        Assert.Equal(
            new[] { 1.7, 2.0, 2.3, 2.6, 2.9000000000000004, 3.2, 3.5, 3.8000000000000007, 4.1000000000000005, 4.4, 4.7 },
            NumpyCompat.Arange(1.7, 5.0, 0.3));
        Assert.Empty(NumpyCompat.Arange(1.0, 1.0, 0.5));
    }

    [Fact]
    public void SearchSorted_left()
    {
        double[] a = { 0.0, 0.25, 0.5, 0.5, 1.0 };
        Assert.Equal(0, NumpyCompat.SearchSortedLeft(a, -1));
        Assert.Equal(2, NumpyCompat.SearchSortedLeft(a, 0.5));
        Assert.Equal(4, NumpyCompat.SearchSortedLeft(a, 0.75));
        Assert.Equal(5, NumpyCompat.SearchSortedLeft(a, 2));
    }

    [Fact]
    public void Stable_argsort_keeps_ties_in_order()
    {
        Assert.Equal(new[] { 1, 3, 0, 2, 4 }, NumpyCompat.ArgSortStable(new[] { 2.0, 1.0, 2.0, 1.0, 3.0 }));
    }

    [Fact]
    public void Float_repr_matches_python_json()
    {
        double[] v = { 1e-05, 1.0, 0.1, 123456789012345678.0, 1e16, 1234567890123456.0, 0.0001, 2.5e-7, -0.0, 100.0, 1.5e300 };
        Assert.Equal(
            "1e-05,1.0,0.1,1.2345678901234568e+17,1e+16,1234567890123456.0,0.0001,2.5e-07,-0.0,100.0,1.5e+300",
            string.Join(",", v.Select(NumpyCompat.PyFloatRepr)));
    }

    [Fact]
    public void Json_strings_are_ascii_escaped_like_python()
    {
        Assert.Equal("\"h\\u00e9llo \\\"q\\\" \\u0007 \\ud83d\\ude00 ~\\u007f\"", NumpyCompat.PyJsonString("héllo \"q\" \u0007 \U0001F600 ~\x7f"));
    }
}
