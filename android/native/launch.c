/* SPDX-License-Identifier: GPL-3.0-or-later
 * Keep the Android VPN file descriptor open in the app. The core receives
 * a duplicate on fd 3. No root access, shell, or on-disk subscription.
 */
#include <jni.h>
#include <errno.h>
#include <fcntl.h>
#include <signal.h>
#include <stdlib.h>
#include <string.h>
#include <sys/prctl.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <sys/wait.h>
#include <unistd.h>
#include <stdio.h>

static int wait_for(pid_t child, int flags) {
    int state = 0;
    pid_t r;
    do { r = waitpid(child, &state, flags); } while (r == -1 && errno == EINTR);
    return r == 0 ? 0 : 1;
}

JNIEXPORT jint JNICALL
Java_io_zexian_client_NativeCore_run(JNIEnv *env, jclass klass, jstring binary,
                                    jstring work, jint tun, jbyteArray config) {
    (void)klass;
    int pair[2] = {-1,-1}, tunnel = -1, control = -1, nullfd = -1, result = -1;
    pid_t parent = getpid();
    const char *exe = (*env)->GetStringUTFChars(env,binary,NULL);
    if (!exe) return -1;
    const char *cwd = (*env)->GetStringUTFChars(env,work,NULL);
    if (!cwd) { (*env)->ReleaseStringUTFChars(env,binary,exe); return -1; }
    jsize n = (*env)->GetArrayLength(env, config);
    jbyte *data = (*env)->GetByteArrayElements(env,config,NULL);
    if (!data || n < 1 || n > 16*1024*1024) goto out;
    if (socketpair(AF_UNIX,SOCK_STREAM|SOCK_CLOEXEC,0,pair) != 0) goto out;
    struct timeval timeout = {10,0};
    if (setsockopt(pair[0],SOL_SOCKET,SO_SNDTIMEO,&timeout,sizeof(timeout))) goto out;
    if (tun >= 0 && (tunnel = fcntl(tun,F_DUPFD_CLOEXEC,16)) < 0) goto out;
    if ((control = fcntl(pair[1],F_DUPFD_CLOEXEC,16)) < 0) goto out;
    nullfd = open("/dev/null",O_RDWR|O_CLOEXEC);
    if (nullfd < 0) goto out;
    char *const args[] = {(char*)exe,"-d",(char*)cwd,"-f","-",NULL};
    char *const environment[] = {"PATH=/system/bin","ANDROID_ROOT=/system",
        "HOME=.","TMPDIR=.","GOMAXPROCS=3","GOMEMLIMIT=96MiB",
        "SSL_CERT_DIR=/apex/com.android.conscrypt/cacerts:/system/etc/security/cacerts",
        "TZ=UTC",NULL};
    pid_t child = fork();
    if (child < 0) goto out;
    if (child == 0) {
        /* Only simple descriptor operations and exec after fork. */
        if (prctl(PR_SET_PDEATHSIG,SIGKILL) != 0 || getppid()!=parent ||
            chdir(cwd) != 0 || dup2(control,0)<0 || dup2(nullfd,1)<0 || dup2(nullfd,2)<0)
            _exit(124);
        if (tunnel >= 0 && dup2(tunnel,3)<0) _exit(125);
        execve(exe,args,environment);
        _exit(126);
    }
    close(pair[1]); pair[1] = -1;
    close(control); control = -1;
    int off=0;
    while (off<n) {
        ssize_t sent=send(pair[0],data+off,(size_t)(n-off),MSG_NOSIGNAL);
        if (sent<0 && errno==EINTR) continue;
        if (sent<=0) break;
        off+=(int)sent;
    }
    shutdown(pair[0],SHUT_WR);
    if (off==n) result=child;
    else if (!wait_for(child,WNOHANG)) { kill(child,SIGKILL); wait_for(child,0); }
out:
    if (pair[0]>=0) close(pair[0]);
    if (pair[1]>=0) close(pair[1]);
    if (tunnel>=0) close(tunnel);
    if (control>=0) close(control);
    if (nullfd>=0) close(nullfd);
    if (data) (*env)->ReleaseByteArrayElements(env,config,data,JNI_ABORT);
    (*env)->ReleaseStringUTFChars(env,work,cwd);
    (*env)->ReleaseStringUTFChars(env,binary,exe);
    return result;
}

JNIEXPORT jboolean JNICALL
Java_io_zexian_client_NativeCore_running(JNIEnv *env,jclass k,jint pid) {
    (void)env; (void)k;
    return pid>1 && !wait_for(pid,WNOHANG);
}
JNIEXPORT void JNICALL
Java_io_zexian_client_NativeCore_finish(JNIEnv *env,jclass k,jint pid) {
    (void)env; (void)k;
    if (pid<=1 || wait_for(pid,WNOHANG)) return;
    kill(pid,SIGTERM);
    for (int i=0; i<20; ++i) {
        if (wait_for(pid,WNOHANG)) return;
        usleep(25000);
    }
    if (!wait_for(pid,WNOHANG)) { kill(pid,SIGKILL); wait_for(pid,0); }
}
