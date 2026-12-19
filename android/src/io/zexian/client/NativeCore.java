package io.zexian.client;

import java.io.*;
import java.util.Arrays;
final class NativeCore implements AutoCloseable {
    static { System.loadLibrary("zxlaunch"); }
    private static native int run(String binary, String cwd, int fd, byte[] config);
    private static native boolean running(int pid);
    private static native void finish(int pid);
    private int pid;
    NativeCore(String exe, File dir, int tun, byte[] cfg) throws IOException {
        try { pid = run(exe, dir.getAbsolutePath(), tun, cfg); }
        finally { Arrays.fill(cfg,(byte)0); }
        if (pid<=1) throw new IOException("core launch");
    }
    synchronized boolean alive() {
        if (pid>1 && running(pid)) return true;
        pid=0; return false;
    }
    synchronized int child() { return pid; }
    @Override public synchronized void close() {
        if (pid>1) finish(pid);
        pid=0;
    }
}
