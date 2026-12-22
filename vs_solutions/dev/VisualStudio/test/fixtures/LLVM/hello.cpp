// Simple C++ fixture for LLVM IR generation and x86-64 native compilation.
extern "C" int puts(const char* text);

class Greeting {
public:
    int answer() const {
        return 40 + 2;
    }
};

int main() {
    Greeting greeting;
    puts("LLVM x64 OK");
    return greeting.answer();
}
