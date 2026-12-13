#pragma once

// BthPort retains the WDM ReferenceObject while it can call the driver. Pass a
// value cookie, never a WDF-context address, across that lifetime boundary.
// All list operations, including dispatch, run under the single registry lock.
typedef void (*EcifircasRoutedCallback)(void *, unsigned int, void *);

typedef struct EcifircasRoute {
    struct EcifircasRoute *Next;
    ULONG_PTR Cookie;
    EcifircasRoutedCallback Callback;
    void *Context;
} EcifircasRoute;

typedef struct EcifircasRoutes {
    EcifircasRoute *First;
    ULONG_PTR LastCookie;
} EcifircasRoutes;

static inline int BindRoute(EcifircasRoutes *routes, EcifircasRoute *route,
                            EcifircasRoutedCallback callback, void *context) {
    if (route->Cookie || routes->LastCookie == ~(ULONG_PTR)0) return 0;
    route->Cookie = ++routes->LastCookie;
    route->Callback = callback;
    route->Context = context;
    route->Next = routes->First;
    routes->First = route;
    return 1;
}

static inline void DispatchRoute(EcifircasRoutes *routes, ULONG_PTR cookie, unsigned int code, void *parameters) {
    for (EcifircasRoute *route = routes->First; route; route = route->Next) {
        if (route->Cookie == cookie) {
            route->Callback(route->Context, code, parameters);
            return;
        }
    }
}

static inline void DetachRoute(EcifircasRoutes *routes, EcifircasRoute *route) {
    if (!route->Cookie) return;
    EcifircasRoute **link = &routes->First;
    while (*link && *link != route) link = &(*link)->Next;
    if (*link) *link = route->Next;
    *route = (EcifircasRoute){0};
}
