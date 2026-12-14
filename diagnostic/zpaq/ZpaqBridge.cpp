// The frame-time diagnostic's door to libzpaq (#4907): compresses one block of bytes with a ZPAQ method into a ZPAQ
// stream block, handing the compressed bytes and how much of the input has been taken to the caller's callbacks as it
// goes. libzpaq (libzpaq.cpp, libzpaq.h) is Matt Mahoney's, public domain, kept here unchanged; see COPYING.
#include "libzpaq.h"

#include <cstring>
#include <stdexcept>

// libzpaq calls this on any error; it is turned into a failure the bridge returns.
void libzpaq::error(const char* message) { throw std::runtime_error(message); }

typedef void(__cdecl* ZpaqWrite)(const unsigned char* data, int length, void* context);
typedef void(__cdecl* ZpaqTaken)(long long taken, void* context);

namespace {

// The block to compress, counting the bytes the compressor takes from it.
class CountedInput : public libzpaq::StringBuffer {
public:
  CountedInput(ZpaqTaken taken, void* context) : taken_(taken), context_(context) {}

  int get() override {
    int c = StringBuffer::get();
    if (c >= 0 && (++count_ & 0xFFFF) == 0) taken_(count_, context_);
    return c;
  }

  int read(char* buffer, int n) override {
    int read = StringBuffer::read(buffer, n);
    count_ += read;
    taken_(count_, context_);
    return read;
  }

private:
  ZpaqTaken taken_;
  void* context_;
  long long count_ = 0;
};

// The compressed bytes, handed on in pieces of up to 64 KiB.
class HandedOutput : public libzpaq::Writer {
public:
  HandedOutput(ZpaqWrite write, void* context) : write_(write), context_(context) {}

  void put(int c) override {
    buffer_[used_++] = (unsigned char)c;
    if (used_ == sizeof buffer_) Flush();
  }

  void Flush() {
    if (used_ > 0) write_(buffer_, used_, context_);
    used_ = 0;
  }

private:
  ZpaqWrite write_;
  void* context_;
  unsigned char buffer_[65536];
  int used_ = 0;
};

}  // namespace

// Compresses input[length] with method (as libzpaq names methods: "56" is method 5 in blocks of up to 64 MiB) into one
// ZPAQ block, naming the file filename (null for a block that goes on with the file of the block before). Answers 0, or
// 1 with the failure written into error[errorSize].
extern "C" int __cdecl ZpaqCompressBlock(const unsigned char* input, int length, const char* method, const char* filename,
                                         ZpaqWrite write, ZpaqTaken taken, void* context, char* error, int errorSize) {
  try {
    CountedInput in(taken, context);
    in.write((const char*)input, length);
    HandedOutput out(write, context);
    libzpaq::compressBlock(&in, &out, method, filename, 0, true);
    out.Flush();
    return 0;
  } catch (const std::exception& failure) {
    strncpy_s(error, errorSize, failure.what(), _TRUNCATE);
    return 1;
  }
}
