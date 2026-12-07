import jetbrains.buildServer.configs.kotlin.*
import jetbrains.buildServer.configs.kotlin.buildSteps.script

/*
 * The Software Factory's AI build configuration (REQ-014 AC2, docs/teamcity.md).
 *
 * The orchestrator queues it through the REST API with two parameters and one password:
 *   factory.bundleUrl          one-time, short-lived link to the run's bundle zip
 *   factory.runId              the factory's run id, for people reading the build
 *   env.COPILOT_GITHUB_TOKEN   the Copilot token, sent as a password parameter
 * It gets no Jira, Bitbucket or TeamCity token. The VCS root is the product repository; TeamCity
 * checks it out with its own read-only credentials. The build never pushes.
 *
 * Verified against the TeamCity docs (2025.11 / REST 2026.2): the file layout, version, BuildType,
 * params/param/password, script/scriptContent, requirements/startsWith, %parameter% references,
 * and vcs { cleanCheckout } (Kotlin DSL VcsSettings: "all files in build's working directory will be
 * deleted before the build is started").
 * UNVERIFIED (the DSL API reference was not reachable): vcs { root(DslContext.settingsRoot) },
 * artifactRules, failureConditions.executionTimeoutMin and a password with an empty default.
 */

version = "2025.11"

project {
    buildType(AiRun)
}

object AiRun : BuildType({
    id("SoftwareFactory_AiRun")
    name = "Software Factory AI run"
    description = "Runs one Software Factory agent run headless with the Copilot CLI. Queued by the orchestrator only."

    params {
        param("factory.bundleUrl", "")
        param("factory.runId", "")
        // The value comes with every queued build; TeamCity hides password values from the UI, logs and REST.
        password("env.COPILOT_GITHUB_TOKEN", "")
    }

    vcs {
        root(DslContext.settingsRoot)
        // Every build starts from a fresh checkout: the tests of an earlier run on this agent
        // could have written anything into the working directory and its .git/ (ADR-0018).
        cleanCheckout = true
    }

    steps {
        script {
            name = "Download the bundle and run the agent"
            scriptContent = """
                set -euo pipefail
                rm -rf .factory factory-out
                mkdir -p .factory
                curl --fail --silent --show-error --proto '=https' --max-time 120 -o .factory/bundle.zip "%factory.bundleUrl%"
                unzip -q .factory/bundle.zip -d .factory
                rm .factory/bundle.zip
                bash .factory/agent/run.sh
            """.trimIndent()
        }
    }

    // patch.diff, run-report.md, trajectory.jsonl, usage.json, test output and exit codes.
    artifactRules = "factory-out => factory-out"

    requirements {
        startsWith("teamcity.agent.jvm.os.name", "Linux")
    }

    failureConditions {
        // At least the longest run timeout in factory/ (40 min) plus the test timeout (15 min) and the checkout.
        executionTimeoutMin = 90
    }
})
