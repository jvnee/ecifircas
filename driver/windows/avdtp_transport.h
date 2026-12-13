#pragma once

#include <ntddk.h>
#include <wdf.h>
#include <bthdef.h>
#include <bthioctl.h>
#include <bthddi.h>

#include "callback_route.h"
#include "open_operation.h"

typedef struct EcifircasTeardown {
    WDFREQUEST Request;
    WDFMEMORY Memory;
    WDFIOTARGET Target;
    BOOLEAN Sdp;
    BOOLEAN Used;
    union {
        struct _BRB_L2CA_CLOSE_CHANNEL Channel;
        struct _BRB_L2CA_UNREGISTER_SERVER Server;
        struct _BRB_PSM Psm;
        HANDLE_SDP Record;
    } Buffer;
} EcifircasTeardown;

NTSTATUS EcifircasPrepareTeardown(WDFDEVICE device, EcifircasTeardown *io, BOOLEAN sdp);
void EcifircasInitializeRoutes(void);

enum { EcifircasMediaMtu = 895 };

typedef struct EcifircasChannel {
    EcifircasRoute Route;
    EcifircasTeardown *Teardown;
    WDFWORKITEM DisconnectWork;
    WDFDEVICE Device;
    WDFIOTARGET Target;
    BTH_PROFILE_DRIVER_INTERFACE Bluetooth;
    BTH_ADDR Address;
    L2CAP_CHANNEL_HANDLE Handle;
    USHORT SendMtu;
    USHORT ReceiveMtu;
    volatile LONG Disconnected;
    BOOLEAN Inbound;
} EcifircasChannel;

typedef struct EcifircasListener {
    BTH_PROFILE_DRIVER_INTERFACE Bluetooth;
    L2CAP_SERVER_HANDLE Handle;
    BTH_ADDR Peer;
    USHORT Psm;
    EcifircasRoute Route;
    EcifircasTeardown *Teardown;
} EcifircasListener;

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasStartListener(WDFDEVICE device, EcifircasListener *listener,
    EcifircasRoutedCallback callback, void *context);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasStopListener(WDFDEVICE device, EcifircasListener *listener);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasAcceptChannel(WDFDEVICE device, EcifircasListener *listener, EcifircasChannel *channel, L2CAP_CHANNEL_HANDLE incoming);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasRejectChannel(WDFDEVICE device, EcifircasListener *listener,
    BTH_ADDR peer, L2CAP_CHANNEL_HANDLE incoming);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasPublishSource(WDFDEVICE device, _Out_ HANDLE_SDP *record);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasWithdrawSource(EcifircasTeardown *io, _Inout_ HANDLE_SDP *record);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasOpenChannel(WDFDEVICE device, EcifircasListener *listener, EcifircasChannel *channel,
                             USHORT mtu, WDFREQUEST parent);

void EcifircasDetachChannel(EcifircasChannel *channel);
void EcifircasDetachListener(EcifircasListener *listener);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasGetLocalAddress(EcifircasChannel *channel, _Out_ BTH_ADDR *address);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasWritePacket(EcifircasChannel *channel, _In_reads_bytes_(length) void *packet, ULONG length);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasReadPacket(EcifircasChannel *channel, _Out_writes_bytes_to_(capacity, *received) void *packet,
                            ULONG capacity, ULONG timeoutMs, _Out_ ULONG *received);

_IRQL_requires_(PASSIVE_LEVEL)
NTSTATUS EcifircasCloseChannel(EcifircasChannel *channel);
