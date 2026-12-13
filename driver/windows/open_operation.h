#pragma once
#include <ntddk.h>
#include <wdf.h>

typedef struct EcifircasOperation {
    KEVENT Cancel;
} EcifircasOperation;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(EcifircasOperation, EcifircasGetOperation);

NTSTATUS EcifircasBeginOpen(WDFREQUEST request);
BOOLEAN EcifircasEndOpen(WDFREQUEST request);
NTSTATUS EcifircasWaitOpen(WDFREQUEST request, KEVENT *event);
NTSTATUS EcifircasSubmitOpen(WDFIOTARGET target, WDFREQUEST parent, void *brb, ULONG size);
