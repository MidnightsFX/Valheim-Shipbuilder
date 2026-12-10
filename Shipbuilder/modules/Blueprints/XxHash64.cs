namespace Shipbuilder.modules.Blueprints {

    // xxHash64 (seed 0). Blueprints are named by the hash of their bytes, so every machine must compute the
    // same value: string.GetHashCode and friends differ between runtimes.
    internal static class XxHash64 {
        private const ulong P1 = 11400714785074694791UL;
        private const ulong P2 = 14029467366897019727UL;
        private const ulong P3 = 1609587929392839161UL;
        private const ulong P4 = 9650029242287828579UL;
        private const ulong P5 = 2870177450012600261UL;

        internal static long Hash(byte[] data) {
            int length = data.Length;
            int i = 0;
            ulong h;
            if (length >= 32) {
                ulong v1 = unchecked(P1 + P2);
                ulong v2 = P2;
                ulong v3 = 0;
                ulong v4 = unchecked(0 - P1);
                while (i <= length - 32) {
                    v1 = Round(v1, Read64(data, i));
                    v2 = Round(v2, Read64(data, i + 8));
                    v3 = Round(v3, Read64(data, i + 16));
                    v4 = Round(v4, Read64(data, i + 24));
                    i += 32;
                }
                h = Rotl(v1, 1) + Rotl(v2, 7) + Rotl(v3, 12) + Rotl(v4, 18);
                h = Merge(h, v1);
                h = Merge(h, v2);
                h = Merge(h, v3);
                h = Merge(h, v4);
            } else {
                h = P5;
            }
            unchecked {
                h += (ulong)length;
                while (i <= length - 8) {
                    h ^= Round(0, Read64(data, i));
                    h = Rotl(h, 27) * P1 + P4;
                    i += 8;
                }
                if (i <= length - 4) {
                    h ^= Read32(data, i) * P1;
                    h = Rotl(h, 23) * P2 + P3;
                    i += 4;
                }
                while (i < length) {
                    h ^= data[i] * P5;
                    h = Rotl(h, 11) * P1;
                    i++;
                }
                h ^= h >> 33;
                h *= P2;
                h ^= h >> 29;
                h *= P3;
                h ^= h >> 32;
                return (long)h;
            }
        }

        private static ulong Round(ulong acc, ulong input) {
            unchecked {
                acc += input * P2;
                acc = Rotl(acc, 31);
                return acc * P1;
            }
        }

        private static ulong Merge(ulong acc, ulong value) {
            unchecked {
                acc ^= Round(0, value);
                return acc * P1 + P4;
            }
        }

        private static ulong Rotl(ulong x, int r) => (x << r) | (x >> (64 - r));

        private static ulong Read64(byte[] b, int i) {
            return b[i] | (ulong)b[i + 1] << 8 | (ulong)b[i + 2] << 16 | (ulong)b[i + 3] << 24
                | (ulong)b[i + 4] << 32 | (ulong)b[i + 5] << 40 | (ulong)b[i + 6] << 48 | (ulong)b[i + 7] << 56;
        }

        private static ulong Read32(byte[] b, int i) {
            return b[i] | (ulong)b[i + 1] << 8 | (ulong)b[i + 2] << 16 | (ulong)b[i + 3] << 24;
        }
    }
}
