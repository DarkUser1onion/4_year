#!/usr/bin/env python3
"""
Test Worker Script — Gentoo Build Farm

This script demonstrates how to integrate with the GentooBuildFarm Worker API.
It simulates a worker agent that:
1. Polls for build tasks
2. Downloads ebuild archives
3. Executes builds (emulated)
4. Submits results

Usage:
    python test-worker.py --server http://localhost:5000 --token <token>

Requirements:
    pip install requests
"""

import argparse
import json
import logging
import os
import sys
import time
import zipfile
from datetime import datetime
from io import BytesIO
from pathlib import Path
from typing import Optional, Tuple

try:
    import requests
except ImportError:
    print("Error: requests library not found. Install it with:")
    print("  pip install requests")
    sys.exit(1)

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s - %(levelname)s - %(message)s"
)
logger = logging.getLogger(__name__)


class WorkerClient:
    """Client for GentooBuildFarm Worker API"""

    def __init__(self, server_url: str, token: str):
        self.server_url = server_url.rstrip("/")
        self.token = token
        self.session = requests.Session()
        self.session.headers.update({
            "Authorization": f"Bearer {token}",
            "User-Agent": "GentooBuildFarm-TestWorker/1.0"
        })

    def get_next_task(self) -> Optional[dict]:
        """Poll for next build task"""
        try:
            response = self.session.get(
                f"{self.server_url}/api/v1/worker/next-task",
                timeout=10
            )
            if response.status_code == 204:
                return None  # No tasks available
            response.raise_for_status()
            return response.json()
        except requests.exceptions.RequestException as e:
            logger.error(f"Failed to get next task: {e}")
            return None

    def download_archive(self, task_id: str) -> Optional[bytes]:
        """Download ebuild archive for a task"""
        try:
            response = self.session.get(
                f"{self.server_url}/api/v1/worker/tasks/{task_id}/archive",
                timeout=30
            )
            response.raise_for_status()
            return response.content
        except requests.exceptions.RequestException as e:
            logger.error(f"Failed to download archive: {e}")
            return None

    def submit_result(
        self,
        task_id: str,
        success: bool,
        output: str,
        duration: int
    ) -> bool:
        """Submit build result"""
        try:
            payload = {
                "taskId": task_id,
                "success": success,
                "output": output,
                "duration": duration
            }
            response = self.session.post(
                f"{self.server_url}/api/v1/worker/complete",
                json=payload,
                timeout=10
            )
            response.raise_for_status()
            logger.info(f"Result submitted for task {task_id}")
            return True
        except requests.exceptions.RequestException as e:
            logger.error(f"Failed to submit result: {e}")
            return False


class BuildSimulator:
    """Simulates ebuild build process"""

    def __init__(self, work_dir: str = "/tmp/gentoo-builds"):
        self.work_dir = Path(work_dir)
        self.work_dir.mkdir(parents=True, exist_ok=True)

    def extract_archive(self, archive_data: bytes) -> Optional[Path]:
        """Extract ebuild archive"""
        try:
            with zipfile.ZipFile(BytesIO(archive_data)) as zf:
                # Find the first category/package directory
                items = zf.namelist()
                if not items:
                    logger.error("Archive is empty")
                    return None

                # Extract to temp directory
                extract_path = self.work_dir / f"task-{time.time()}"
                extract_path.mkdir(parents=True, exist_ok=True)
                zf.extractall(extract_path)
                logger.info(f"Extracted archive to {extract_path}")
                return extract_path
        except Exception as e:
            logger.error(f"Failed to extract archive: {e}")
            return None

    def simulate_build(self, extract_path: Path) -> Tuple[bool, str]:
        """Simulate build execution"""
        output = []
        output.append("=" * 70)
        output.append("Gentoo Build Simulator")
        output.append(f"Started: {datetime.now().isoformat()}")
        output.append("=" * 70)
        output.append("")

        try:
            # Find ebuild file
            ebuild_files = list(extract_path.glob("**/*.ebuild"))
            if not ebuild_files:
                return False, "\n".join(output + ["ERROR: No ebuild files found"])

            ebuild_path = ebuild_files[0]
            output.append(f"Building: {ebuild_path.relative_to(extract_path)}")
            output.append("")

            # Simulate build phases
            phases = ["unpack", "prepare", "configure", "compile", "install", "package"]
            for phase in phases:
                output.append(f">>> {phase.upper()}")
                time.sleep(0.1)  # Simulate work
                output.append(f"    [OK]")

            output.append("")
            output.append("=" * 70)
            output.append("Build completed successfully!")
            output.append("=" * 70)

            return True, "\n".join(output)

        except Exception as e:
            output.append("")
            output.append(f"ERROR: {e}")
            return False, "\n".join(output)

    def cleanup(self, path: Path):
        """Clean up temporary files"""
        try:
            import shutil
            shutil.rmtree(path)
            logger.info(f"Cleaned up {path}")
        except Exception as e:
            logger.warning(f"Failed to cleanup {path}: {e}")


def main():
    parser = argparse.ArgumentParser(
        description="Test Worker for GentooBuildFarm"
    )
    parser.add_argument(
        "--server",
        default="http://localhost:5000",
        help="Server URL (default: http://localhost:5000)"
    )
    parser.add_argument(
        "--token",
        required=True,
        help="Worker API token"
    )
    parser.add_argument(
        "--interval",
        type=int,
        default=5,
        help="Poll interval in seconds (default: 5)"
    )
    parser.add_argument(
        "--max-tasks",
        type=int,
        default=0,
        help="Max tasks to process (0 = infinite)"
    )
    parser.add_argument(
        "--work-dir",
        default="/tmp/gentoo-builds",
        help="Working directory for builds"
    )

    args = parser.parse_args()

    logger.info("Starting GentooBuildFarm Test Worker")
    logger.info(f"Server: {args.server}")
    logger.info(f"Worker interval: {args.interval}s")

    client = WorkerClient(args.server, args.token)
    simulator = BuildSimulator(args.work_dir)
    tasks_processed = 0

    try:
        while True:
            # Check if we've reached max tasks
            if args.max_tasks > 0 and tasks_processed >= args.max_tasks:
                logger.info(f"Max tasks ({args.max_tasks}) reached. Exiting.")
                break

            # Poll for task
            logger.info("Polling for next task...")
            task = client.get_next_task()

            if task is None:
                logger.info(f"No tasks available. Waiting {args.interval}s...")
                time.sleep(args.interval)
                continue

            logger.info(f"Got task: {task['id']} ({task['packageName']})")
            task_id = task["id"]
            start_time = time.time()

            # Download archive
            logger.info("Downloading ebuild archive...")
            archive = client.download_archive(task_id)
            if archive is None:
                logger.error("Failed to download archive. Skipping task.")
                continue

            # Extract and build
            logger.info("Extracting archive...")
            extract_path = simulator.extract_archive(archive)
            if extract_path is None:
                logger.error("Failed to extract archive. Skipping task.")
                continue

            logger.info("Starting build simulation...")
            success, output = simulator.simulate_build(extract_path)
            duration = int(time.time() - start_time)

            # Submit result
            logger.info(f"Submitting result (success={success}, duration={duration}s)...")
            if client.submit_result(task_id, success, output, duration):
                tasks_processed += 1
                logger.info(f"Task completed. Total: {tasks_processed}")
            else:
                logger.error("Failed to submit result.")

            # Cleanup
            simulator.cleanup(extract_path)

            # Wait before next poll
            if args.max_tasks == 0 or tasks_processed < args.max_tasks:
                logger.info(f"Waiting {args.interval}s before next poll...")
                time.sleep(args.interval)

    except KeyboardInterrupt:
        logger.info("Worker interrupted by user")
    except Exception as e:
        logger.error(f"Unexpected error: {e}", exc_info=True)
        sys.exit(1)

    logger.info(f"Worker stopped. Total tasks processed: {tasks_processed}")


if __name__ == "__main__":
    main()
