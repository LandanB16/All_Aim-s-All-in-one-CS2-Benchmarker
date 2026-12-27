#pragma once
// Part of the stand-in for PresentMon's log library, see Log.h.

namespace pmon::util::log
{
	enum class Level { None, Fatal, Error, Warning, Info, Performance, Debug, Verbose, Verbose2 };

	struct GlobalPolicy
	{
		static GlobalPolicy& Get() noexcept { static GlobalPolicy policy; return policy; }
		Level GetLogLevel() const noexcept { return Level::Error; }
		bool GetExceptionTrace() const noexcept { return false; }
		bool GetSehTracing() const noexcept { return false; }
	};
}
