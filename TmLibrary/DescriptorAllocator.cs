namespace TmLibrary;

public class DescriptorAllocator
{
    private UInt64[] buffer;
    private int currentDesc = 0;
    
    public int Count { get; private set; }
    public int AllocatedCount { get; private set; }
    public int FreeCount => this.Count - this.AllocatedCount;

    public DescriptorAllocator(int size)
    {
        buffer = new UInt64[(size + 7) / 8];
        this.Count = size;
        this.AllocatedCount = 0;
    }

    public int Allocate()
    {
        int word = currentDesc >> 3;
        int bit = currentDesc & 7;
        int startWord = word;
        do
        {
            UInt64 w = buffer[word] >> bit;
            do
            {
                if ((w & 1) == 0)
                {
                    int c = ((word << 3) | bit);
                    this.currentDesc = c + 1;
                    this.AllocatedCount++;
                    return c;
                }

                w >>= 1;
            } while (bit++ < 8);

            bit = 0;
            word++;
            if (word == this.buffer.Length)
                word = 0;
        } while (word != startWord);

        return -1;
    }

    public bool Free(int d)
    {
        int word = d >> 3;
        int bit = d & 7;
        UInt64 mask = (1u << bit);
        if ((this.buffer[word] & mask) != 0)
        {
            this.buffer[word] &= ~mask;
            this.AllocatedCount--;
            return true;
        }

        return false;
    }
}