#include "bluetooth_timeout.h"

int main(void) {
    if (EcifircasReadTimeout(0) != 0) return 1;
    if (EcifircasReadTimeout(5) != -50000) return 2;
    if (EcifircasReadTimeout(2000) != -20000000) return 3;
    if (EcifircasReadTimeout(0xffffffffu) != -42949672950000LL) return 4;
    return 0;
}
