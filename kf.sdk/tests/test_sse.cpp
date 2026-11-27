// The Server-Sent Events reader: a byte stream in, the payloads of the frames
// it carries out. The stream arrives in chunks that cut wherever the network
// likes, so a frame is only read once every byte of it has been seen.

#include "kf/sdk/http/SseFrameParser.hpp"
#include "kf/sdk/http/SseOutcome.hpp"

#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    /// Reads a source file of the project, so a guard can look at the code.
    std::string readSource(const std::string& relativePath) {
        std::ifstream file(std::string(KF_SDK_SOURCE_DIR) + "/" + relativePath);
        std::stringstream buffer;
        buffer << file.rdbuf();
        return buffer.str();
    }

}

int main() {
    {
        kf::http::SseFrameParser parser;
        const auto frames = parser.feed("data: {\"a\":1}\n\n");
        check(frames.size() == 1, "one complete frame is read");
        check(!frames.empty() && frames[0] == "{\"a\":1}", "the payload is the data line");
    }

    {
        // A frame that arrives in two chunks is only read once it is complete.
        kf::http::SseFrameParser parser;
        check(parser.feed("data: {\"a\":").empty(), "an incomplete frame is not read");
        const auto frames = parser.feed("1}\n\n");
        check(frames.size() == 1, "the frame is read once the rest arrives");
    }

    {
        kf::http::SseFrameParser parser;
        const auto frames = parser.feed(": a comment\n\ndata: {\"b\":2}\n\n");
        check(frames.size() == 1, "a comment produces no frame");
        check(!frames.empty() && frames[0] == "{\"b\":2}", "the frame after the comment is read");
    }

    {
        kf::http::SseFrameParser parser;
        const auto frames = parser.feed("data: one\ndata: two\n\n");
        check(frames.size() == 1, "the lines of one frame become one payload");
        check(!frames.empty() && frames[0] == "one\ntwo", "the data lines are joined");
    }

    {
        kf::http::SseFrameParser parser;
        const auto frames = parser.feed("data: {\"c\":3}\n\ndata: {\"d\":4}\n\n");
        check(frames.size() == 2, "two frames in one chunk are both read");
    }

    {
        // What the stream reports decides what the command says and whether it
        // exits with a non-zero code.
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{404}) == "There is no match with that id.",
              "a 404 says that there is no match with that id");
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{500}) == "The stream ended (HTTP 500).",
              "another status says that the stream ended with that status");
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{200}).empty(),
              "a stream that ran has nothing to report");
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{
                  std::unexpected(std::string("Transfer closed with outstanding read data remaining"))})
                  == "The stream ended: Transfer closed with outstanding read data remaining.",
              "a transport error says what happened to the connection");
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{
                  std::unexpected(std::string("Connection refused."))})
                  == "The stream ended: Connection refused.",
              "a transport error that ends with a period keeps that period");
        check(kf::http::describeStreamOutcome(kf::http::SseOutcome{
                  std::unexpected(std::string(""))})
                  == "The stream ended.",
              "a transport error without a message still says that the stream ended");
    }

    {
        // The play command used to detach its two threads and return while they
        // were still inside std::cin and libcurl - the static destructors of
        // std::ios_base::Init then ran under them.
        const auto source = readSource("../kf.client/src/cli/CliApp.cpp");
        check(source.find(".detach()") == std::string::npos,
              "the play command detaches no thread");
        check(source.find("quick_exit") != std::string::npos,
              "the play command ends the process without the static destructors");
    }

    if (failures == 0) {
        std::cout << "All SSE tests passed!\n";
        return 0;
    }
    std::cerr << failures << " SSE test(s) failed.\n";
    return 1;
}
