#pragma once
// A stand-in for PresentMon's log library, written for CS2 Benchmark. The console program of PresentMon gives its log no
// destination (PresentMon/LogSetup.cpp there returns an empty channel), so nothing is lost without the library, and
// neither it nor cereal and concurrentqueue have to be built. What the program itself tells the user does not go through it.
#include <string>
#include "GlobalPolicy.h"

namespace pmon::util::log
{
	struct NoEntry
	{
		template<class... A> NoEntry& note(A&&...) { return *this; }
		template<class... A> NoEntry& hr(A&&...) { return *this; }
		template<class... A> NoEntry& code(A&&...) { return *this; }
		template<class... A> NoEntry& first(A&&...) { return *this; }
		template<class... A> NoEntry& every(A&&...) { return *this; }
		template<class... A> NoEntry& pmwatch(A&&...) { return *this; }
		NoEntry& diag() { return *this; }
	};
	struct Nothing { template<class T> void operator&(T&&) const {} };
}

// the text of an entry is not even put together
#define pmlog_(level) true ? (void)0 : ::pmon::util::log::Nothing{} & ::pmon::util::log::NoEntry{}
#define pmlog_fatal pmlog_(0).note
#define pmlog_error pmlog_(0).note
#define pmlog_warn pmlog_(0).note
#define pmlog_info pmlog_(0).note
#define pmlog_dbg pmlog_(0).note
#define pmlog_verb(tag) pmlog_(0).note
