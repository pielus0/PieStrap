using Xunit;

namespace PieStrap.Tests;

public class ClipRangeTests
{
    [Fact]
    public void Ends_stay_inside_the_clip_and_start_snaps_to_a_key_frame()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var range = new ClipRange();
                range.Load(10, [0, 0.5, 1, 4.5, 9.5]);
                Assert.Equal((0d, 10d), (range.Start, range.End));

                range.MoveStart(3.9);
                Assert.Equal(4.5, range.Start);
                range.MoveEnd(1); // en az bir saniye kalır
                Assert.Equal(5.5, range.End);
                range.MoveStart(99);
                Assert.Equal(4.5, range.Start);
                range.MoveEnd(99);
                Assert.Equal(10, range.End);

                range.Load(0.6, [0]); // bir saniyeden kısa klip bütün kalır
                range.MoveEnd(0);
                Assert.Equal(0.6, range.End, 3);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
