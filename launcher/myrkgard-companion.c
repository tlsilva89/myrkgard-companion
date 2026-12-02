// myrkgard-companion: ponto de entrada único do port Linux (mesmo padrão do QuestLog-Linux).
//
// 1. Roda packaging/update.sh SEM capabilities (recompila dist/app se o código mudou).
//    Pular com MYRKGARD_SKIP_UPDATE=1.
// 2. Eleva cap_net_raw/cap_net_admin ao conjunto *ambient* e executa dist/app/MyrkgardCompanion.
//
// Por que um launcher: `setcap` direto no executável do app (a) se perde a cada `dotnet publish` e
// (b) faz o kernel rodar em secure-execution. Este binário guarda `cap_net_raw,cap_net_admin+p`;
// capabilities ambient atravessam o execve sem secure-execution. Spec: .claude/tech/adr/ADR-005.
//
// Caminhos fixos relativos a este binário (<root>/bin/myrkgard-companion): só executa
// <root>/packaging/update.sh e <root>/dist/app/MyrkgardCompanion.
#define _GNU_SOURCE
#include <errno.h>
#include <libgen.h>
#include <limits.h>
#include <linux/capability.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/prctl.h>
#include <sys/syscall.h>
#include <sys/wait.h>
#include <unistd.h>

static const int CAPS[] = {CAP_NET_RAW, CAP_NET_ADMIN};
#define CAP_COUNT (sizeof(CAPS) / sizeof(CAPS[0]))

static int raise_ambient(void) {
    struct __user_cap_header_struct header = {.version = _LINUX_CAPABILITY_VERSION_3, .pid = 0};
    struct __user_cap_data_struct data[2];
    if (syscall(SYS_capget, &header, data) != 0) return -1;

    for (size_t i = 0; i < CAP_COUNT; i++) {
        int cap = CAPS[i];
        if (!(data[cap / 32].permitted & (1u << (cap % 32)))) {
            errno = EPERM;
            return -1;
        }
        // Ambient exige a capability em permitted E inheritable.
        data[cap / 32].inheritable |= 1u << (cap % 32);
    }
    if (syscall(SYS_capset, &header, data) != 0) return -1;

    for (size_t i = 0; i < CAP_COUNT; i++) {
        if (prctl(PR_CAP_AMBIENT, PR_CAP_AMBIENT_RAISE, CAPS[i], 0, 0) != 0) return -1;
    }
    return 0;
}

// Nenhuma capability ambient foi elevada ainda: o bash/dotnet do update recebem permitted vazio.
static void run_update(const char *root) {
    char script[PATH_MAX];
    if (snprintf(script, sizeof(script), "%s/packaging/update.sh", root) >= (int)sizeof(script)) return;
    if (access(script, X_OK) != 0) return;

    pid_t child = fork();
    if (child < 0) {
        perror("myrkgard-companion: fork");
        return;
    }
    if (child == 0) {
        if (chdir(root) != 0) _exit(1);
        execl(script, script, (char *)NULL);
        fprintf(stderr, "myrkgard-companion: não consegui rodar o update: %s\n", strerror(errno));
        _exit(1);
    }
    int status;
    while (waitpid(child, &status, 0) < 0 && errno == EINTR) {
    }
}

int main(int argc, char **argv) {
    char self[PATH_MAX];
    ssize_t length = readlink("/proc/self/exe", self, sizeof(self) - 1);
    if (length < 0) {
        perror("myrkgard-companion: readlink /proc/self/exe");
        return 1;
    }
    self[length] = '\0';

    char root[PATH_MAX];
    snprintf(root, sizeof(root), "%s", dirname(dirname(self)));

    char app[PATH_MAX];
    if (snprintf(app, sizeof(app), "%s/dist/app/MyrkgardCompanion", root) >= (int)sizeof(app)) {
        fprintf(stderr, "myrkgard-companion: caminho longo demais\n");
        return 1;
    }

    // Variáveis da Steam (overlay/runtime) vazariam bibliotecas para o processo .NET.
    unsetenv("LD_PRELOAD");
    unsetenv("LD_LIBRARY_PATH");

    const char *skip = getenv("MYRKGARD_SKIP_UPDATE");
    if (!skip || strcmp(skip, "1") != 0) run_update(root);

    if (raise_ambient() != 0) {
        fprintf(stderr, "myrkgard-companion: sem capabilities (%s); captura desativada — rode packaging/setup-caps.sh\n",
                strerror(errno));
    }

    char **args = calloc((size_t)argc + 1, sizeof(char *));
    if (!args) return 1;
    args[0] = app;
    for (int i = 1; i < argc; i++) args[i] = argv[i];

    execv(app, args);
    fprintf(stderr, "myrkgard-companion: não consegui executar %s: %s (rode packaging/update.sh)\n", app, strerror(errno));
    return 127;
}
