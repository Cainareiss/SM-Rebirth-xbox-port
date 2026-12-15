// The bridge between the game and Luau (#4973). Only numbers, booleans, text and handles cross it, so that another
// language can stand behind the same boundary, and no error does: Luau raises its errors as C++ exceptions, which must
// never unwind through the game's frames, nor the game's through Luau's.
#include "lua.h"
#include "lualib.h"
#include "luacode.h"

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <initializer_list>

#if defined(_WIN32)
#define BRIDGE extern "C" __declspec(dllexport)
#else
#define BRIDGE extern "C" __attribute__((visibility("default")))
#endif

enum Kind : int { KindNil = 0, KindBoolean = 1, KindNumber = 2, KindText = 3, KindHandle = 4 };

struct Value
{
    int kind;
    int length;
    double number; // a number; a boolean as 0 or 1; a handle's number, which a double holds exactly
    const char* text;
};

constexpr int MostValues = 16;

// Calls the game's function: how many results it wrote, or -1 with the error written.
typedef int (*CallGame)(void* context, int function, const Value* arguments, int count, Value* results, char* error, int errorSize);

struct Mod
{
    lua_State* L;
    CallGame call;
    void* context;
    const volatile int* stop;
};

static Mod* modOf(lua_State* L) { return static_cast<Mod*>(lua_callbacks(L)->userdata); }

static void put(lua_State* L, const Value& value)
{
    switch (value.kind)
    {
    case KindBoolean: lua_pushboolean(L, value.number != 0); break;
    case KindNumber: lua_pushnumber(L, value.number); break;
    case KindText: lua_pushlstring(L, value.text, size_t(value.length)); break;
    case KindHandle: lua_rawgeti(L, LUA_REGISTRYINDEX, int(value.number)); break;
    default: lua_pushnil(L); break;
    }
}

// Reads the value at an index; false where it is of a type that does not cross. A thing is the table the bridge made
// for it, known by its place in the table of things rather than by a field, which a script could write.
static bool take(lua_State* L, int index, Value& value)
{
    value = {};
    switch (lua_type(L, index))
    {
    case LUA_TNIL: case LUA_TNONE: return true;
    case LUA_TBOOLEAN: value.kind = KindBoolean; value.number = lua_toboolean(L, index); return true;
    case LUA_TNUMBER: value.kind = KindNumber; value.number = lua_tonumber(L, index); return true;
    case LUA_TSTRING:
    {
        size_t length = 0;
        value.kind = KindText;
        value.text = lua_tolstring(L, index, &length);
        value.length = int(length);
        return true;
    }
    case LUA_TTABLE:
    {
        index = lua_absindex(L, index);
        lua_getfield(L, LUA_REGISTRYINDEX, "things");
        lua_pushvalue(L, index);
        lua_rawget(L, -2);
        bool known = lua_isnumber(L, -1) != 0;
        value.kind = KindHandle;
        value.number = lua_tonumber(L, -1);
        lua_pop(L, 2);
        return known;
    }
    default: return false;
    }
}

static int callGame(lua_State* L)
{
    Mod* mod = modOf(L);
    int function = lua_tointeger(L, lua_upvalueindex(1));
    int count = lua_gettop(L);
    if (count > MostValues)
        luaL_error(L, "%d values given where at most %d can be", count, MostValues);
    Value arguments[MostValues];
    for (int at = 0; at < count; at++)
        if (!take(L, at + 1, arguments[at]))
            luaL_error(L, "argument %d is a %s, which cannot be given to the game", at + 1, luaL_typename(L, at + 1));
    Value results[MostValues] = {};
    char error[1024] = {};
    int given = mod->call(mod->context, function, arguments, count, results, error, int(sizeof(error)));
    if (given < 0)
        luaL_error(L, "%s", error);
    luaL_checkstack(L, given, "results");
    for (int at = 0; at < given; at++)
        put(L, results[at]);
    return given;
}

// Asked by Luau at every loop and call: the player has asked for the script to stop (#4973). Nothing else stops one.
static void interrupt(lua_State* L, int gc)
{
    if (gc >= 0 || *modOf(L)->stop == 0)
        return;
    luaL_where(L, 0);
    lua_pushstring(L, "stopped by the player");
    lua_concat(L, 2);
    lua_error(L);
}

static void drop(lua_State* L, const char* table, const char* name)
{
    if (table)
        lua_getglobal(L, table);
    else
        lua_pushvalue(L, LUA_GLOBALSINDEX);
    lua_pushnil(L);
    lua_setfield(L, -2, name);
    lua_pop(L, 1);
}

static int open(lua_State* L)
{
    // Neither os nor debug: a script has no clock, no file and no way out of its own code.
    const luaL_Reg libraries[] = {
        {"", luaopen_base}, {LUA_TABLIBNAME, luaopen_table}, {LUA_STRLIBNAME, luaopen_string}, {LUA_MATHLIBNAME, luaopen_math},
        {LUA_BITLIBNAME, luaopen_bit32}, {LUA_UTF8LIBNAME, luaopen_utf8}, {LUA_COLIBNAME, luaopen_coroutine},
    };
    for (const luaL_Reg& library : libraries)
    {
        lua_pushcfunction(L, library.func, library.name);
        lua_pushstring(L, library.name);
        lua_call(L, 1, 0);
    }
    // What would make one play differ from the next: chance comes from the game alone.
    drop(L, "math", "random");
    drop(L, "math", "randomseed");
    for (const char* name : {"gcinfo", "collectgarbage", "getfenv", "setfenv", "newproxy", "print"})
        drop(L, nullptr, name);
    lua_newtable(L);
    lua_setfield(L, LUA_REGISTRYINDEX, "things");
    lua_newtable(L);
    lua_setfield(L, LUA_REGISTRYINDEX, "kinds");
    return 0;
}

static void tell(lua_State* L, char* error, int errorSize)
{
    const char* text = lua_tostring(L, -1);
    snprintf(error, size_t(errorSize), "%s", text ? text : "an error that is not text");
    lua_pop(L, 1);
}

static void* allocate(void*, void* block, size_t, size_t size)
{
    if (size == 0)
    {
        free(block);
        return nullptr;
    }
    return realloc(block, size);
}

BRIDGE Mod* ModOpen(CallGame call, void* context, const int* stop, char* error, int errorSize)
{
    lua_State* L = lua_newstate(allocate, nullptr);
    if (!L)
    {
        snprintf(error, size_t(errorSize), "no memory for a mod's code");
        return nullptr;
    }
    Mod* mod = new Mod{L, call, context, stop};
    lua_callbacks(L)->userdata = mod;
    if (lua_cpcall(L, open, nullptr) != 0)
    {
        tell(L, error, errorSize);
        lua_close(L);
        delete mod;
        return nullptr;
    }
    lua_callbacks(L)->interrupt = interrupt;
    return mod;
}

BRIDGE void ModClose(Mod* mod)
{
    lua_close(mod->L);
    delete mod;
}

struct Offer { const char* kind; const char* name; int function; };

static int offer(lua_State* L)
{
    const Offer* offered = static_cast<const Offer*>(lua_tolightuserdata(L, 1));
    lua_getfield(L, LUA_REGISTRYINDEX, "kinds");
    lua_getfield(L, -1, offered->kind);
    if (lua_isnil(L, -1))
    {
        lua_pop(L, 1);
        lua_newtable(L);
        lua_pushvalue(L, -1);
        lua_setfield(L, -3, offered->kind);
    }
    lua_pushinteger(L, offered->function);
    lua_pushcclosure(L, callGame, offered->name, 1);
    lua_setfield(L, -2, offered->name);
    return 0;
}

// Offers one of the game's functions to the mod, as a method of the things of a kind.
BRIDGE int ModOffer(Mod* mod, const char* kind, const char* name, int function, char* error, int errorSize)
{
    Offer offered{kind, name, function};
    if (lua_cpcall(mod->L, offer, &offered) == 0)
        return 1;
    tell(mod->L, error, errorSize);
    return 0;
}

struct Load { const char* name; const char* code; size_t size; int module; };

static int load(lua_State* L)
{
    Load* loaded = static_cast<Load*>(lua_tolightuserdata(L, 1));
    // Each file has globals of its own, over the libraries, which are closed to it.
    lua_State* thread = lua_newthread(L);
    luaL_sandboxthread(thread);
    if (luau_load(thread, loaded->name, loaded->code, loaded->size, 0) != 0)
    {
        lua_xmove(thread, L, 1);
        lua_error(L);
    }
    lua_xmove(thread, L, 1);
    lua_call(L, 0, 1);
    if (!lua_istable(L, -1))
        luaL_error(L, "%s returns no table of functions", loaded->name + 1);
    loaded->module = lua_ref(L, -1);
    return 0;
}

// Compiles and runs a file of code, and gives the number of the table of functions it returns; 0 for an error.
BRIDGE int ModLoad(Mod* mod, const char* name, const char* source, int length, char* error, int errorSize)
{
    luaL_sandbox(mod->L);
    lua_CompileOptions options = {};
    options.optimizationLevel = 1;
    options.debugLevel = 1;
    size_t size = 0;
    char* code = luau_compile(source, size_t(length), &options, &size);
    Load loaded{name, code, size, 0};
    int status = lua_cpcall(mod->L, load, &loaded);
    free(code);
    if (status == 0)
        return loaded.module;
    tell(mod->L, error, errorSize);
    return 0;
}

struct Find { int module; const char* name; int found; };

static int find(lua_State* L)
{
    Find* wanted = static_cast<Find*>(lua_tolightuserdata(L, 1));
    lua_rawgeti(L, LUA_REGISTRYINDEX, wanted->module);
    lua_rawgetfield(L, -1, wanted->name);
    if (lua_isnil(L, -1))
        return 0;
    if (!lua_isfunction(L, -1))
        luaL_error(L, "\"%s\" is a %s, not a function", wanted->name, luaL_typename(L, -1));
    wanted->found = lua_ref(L, -1);
    return 0;
}

// The number of a module's function; 0 where it has none, and -1 for an error.
BRIDGE int ModFind(Mod* mod, int module, const char* name, char* error, int errorSize)
{
    Find wanted{module, name, 0};
    if (lua_cpcall(mod->L, find, &wanted) == 0)
        return wanted.found;
    tell(mod->L, error, errorSize);
    return -1;
}

struct Thing { int module; const char* kind; int thing; };

static int make(lua_State* L)
{
    Thing* made = static_cast<Thing*>(lua_tolightuserdata(L, 1));
    // A thing is a table of the script's own to write in. What it lacks is looked for in the script's functions, laid
    // over what the game offers things of its kind.
    lua_newtable(L);
    lua_newtable(L);
    lua_newtable(L);
    lua_getfield(L, LUA_REGISTRYINDEX, "kinds");
    lua_getfield(L, -1, made->kind);
    if (lua_isnil(L, -1))
        luaL_error(L, "the game has no kind of thing named \"%s\"", made->kind);
    lua_pushnil(L);
    while (lua_next(L, -2) != 0)
    {
        lua_pushvalue(L, -2);
        lua_insert(L, -2);
        lua_rawset(L, -6);
    }
    lua_pop(L, 2);
    lua_rawgeti(L, LUA_REGISTRYINDEX, made->module);
    lua_pushnil(L);
    while (lua_next(L, -2) != 0)
    {
        lua_pushvalue(L, -2);
        lua_insert(L, -2);
        lua_rawset(L, -5);
    }
    lua_pop(L, 1);
    lua_setfield(L, -2, "__index");
    lua_pushstring(L, "closed");
    lua_setfield(L, -2, "__metatable");
    lua_setmetatable(L, -2);
    made->thing = lua_ref(L, -1);
    lua_getfield(L, LUA_REGISTRYINDEX, "things");
    lua_pushvalue(L, -2);
    lua_pushinteger(L, made->thing);
    lua_rawset(L, -3);
    return 0;
}

// Makes the script's side of one of the game's things, and gives its handle; 0 for an error.
BRIDGE int ModMake(Mod* mod, int module, const char* kind, char* error, int errorSize)
{
    Thing made{module, kind, 0};
    if (lua_cpcall(mod->L, make, &made) == 0)
        return made.thing;
    tell(mod->L, error, errorSize);
    return 0;
}

static int forget(lua_State* L)
{
    int thing = *static_cast<int*>(lua_tolightuserdata(L, 1));
    lua_getfield(L, LUA_REGISTRYINDEX, "things");
    lua_rawgeti(L, LUA_REGISTRYINDEX, thing);
    lua_pushnil(L);
    lua_rawset(L, -3);
    lua_unref(L, thing);
    return 0;
}

// Forgets a thing that is gone: a script that kept it is told so when it next gives it to the game.
BRIDGE int ModForget(Mod* mod, int thing, char* error, int errorSize)
{
    if (lua_cpcall(mod->L, forget, &thing) == 0)
        return 1;
    tell(mod->L, error, errorSize);
    return 0;
}

// Calls a script's function: how many results it gave, or -1 with the error written. Text among the results is good
// until the mod's code is next called.
BRIDGE int ModCall(Mod* mod, int function, const Value* arguments, int count, Value* results, char* error, int errorSize)
{
    lua_State* L = mod->L;
    int top = lua_gettop(L);
    if (!lua_checkstack(L, count + 4))
    {
        snprintf(error, size_t(errorSize), "the mod's code calls itself too deeply");
        return -1;
    }
    lua_rawgeti(L, LUA_REGISTRYINDEX, function);
    for (int at = 0; at < count; at++)
        put(L, arguments[at]);
    if (lua_pcall(L, count, LUA_MULTRET, 0) != 0)
    {
        tell(L, error, errorSize);
        return -1;
    }
    int given = lua_gettop(L) - top;
    if (given > MostValues)
    {
        snprintf(error, size_t(errorSize), "the function gives %d values where at most %d can be", given, MostValues);
        lua_settop(L, top);
        return -1;
    }
    for (int at = 0; at < given; at++)
    {
        if (!take(L, top + 1 + at, results[at]))
        {
            snprintf(error, size_t(errorSize), "result %d is a %s, which cannot be given to the game", at + 1, luaL_typename(L, top + 1 + at));
            lua_settop(L, top);
            return -1;
        }
    }
    lua_settop(L, top);
    return given;
}
