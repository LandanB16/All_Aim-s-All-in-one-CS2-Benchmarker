#pragma once
// Part of the stand-in for PresentMon's log library, see Log.h. No stack traces are made.
#include <memory>
#include <string>

namespace pmon::util::log
{
	class StackTrace
	{
	public:
		static std::shared_ptr<StackTrace> Here(int = 0) { return {}; }
		void Resolve() {}
		std::string ToString() const { return {}; }
	};
}
