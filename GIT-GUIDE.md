# e-commerce_project
# GitHub Collaboration Guide
## Working Together on a Project with Git and GitHub

**Purpose:** This guide defines a shared Git workflow for two developers collaborating on the same project.

Both developers should follow these conventions to avoid losing work, overwriting each other's changes, and creating unnecessary merge conflicts.

---

# 1. Understanding the Git Workflow

Before starting, understand the role of each branch:

| Branch | Purpose |
|---|---|
| `main` | Stable and tested version of the project |
| `develop` | Integration branch for completed features (optional) |
| `feature/...` | New features |
| `bugfix/...` | Bug fixes |
| `hotfix/...` | Urgent fixes |

**Golden rule: Never work directly on `main`.**

Each developer creates their own branch, works independently, and submits their changes through a Pull Request (PR).

### Recommended workflow

```text
                 main
                   |
                   |
                develop
                   |
          +--------+--------+
          |                 |
     feature/login     feature/product
          |                 |
      Developer 1       Developer 2
          |                 |
        Commit            Commit
          |                 |
         Push              Push
          |                 |
          +--------+--------+
                   |
              Pull Requests
                   |
             Code Review
                   |
                 Merge
                   |
                develop
                   |
             Tested Version
                   |
                  main
```

For a small project, you can simplify this by creating feature branches directly from `main`.

---

# 2. Initial Repository Setup

There are two possible situations.

## Case A: The repository already exists on GitHub

Each developer clones the repository:

```bash
git clone https://github.com/USERNAME/PROJECT_NAME.git
```

Navigate into the project:

```bash
cd PROJECT_NAME
```

Check the configured remote:

```bash
git remote -v
```

Expected output:

```text
origin  https://github.com/USERNAME/PROJECT_NAME.git (fetch)
origin  https://github.com/USERNAME/PROJECT_NAME.git (push)
```

`origin` is the default name given to the remote repository.

You do not need to add it manually after cloning.

## Case B: The project already exists locally

If you created the project locally and want to connect it to GitHub:

Initialize Git:

```bash
git init
```

Add all project files:

```bash
git add .
```

Create the initial commit:

```bash
git commit -m "Initial commit"
```

Connect your local repository to GitHub:

```bash
git remote add origin https://github.com/USERNAME/PROJECT_NAME.git
```

Rename the current branch to `main`:

```bash
git branch -M main
```

Push the initial version:

```bash
git push -u origin main
```

The `-u` option establishes the upstream tracking relationship, allowing you to use `git push` and `git pull` without specifying the remote and branch every time.

**Important:** If the GitHub repository already contains commits, such as a README or license, cloning it first is generally easier than connecting two independently initialized repositories.

---

# 3. Creating and Managing Branches

## 3.1 Check your current branch

```bash
git branch
```

The current branch is marked with `*`.

To see all local and remote branches:

```bash
git branch -a
```

## 3.2 Create a new branch

Example: Developer 1 is implementing authentication.

```bash
git switch -c feature/authentication
```

This command:
1. Creates the branch.
2. Switches to it.

Developer 2 might create:

```bash
git switch -c feature/product-management
```

## 3.3 Switch between branches

```bash
git switch main
```

Or:

```bash
git switch feature/authentication
```

**Important:** Before switching branches, commit or safely stash your changes. Git may prevent switching if doing so would overwrite uncommitted work.

## 3.4 Delete a local branch

After successfully merging a feature:

```bash
git branch -d feature/authentication
```

To force-delete an unmerged local branch:

```bash
git branch -D feature/authentication
```

Use `-D` only when you are certain you no longer need its changes.

---

# 4. Working on Your Feature

Each developer should work on their own branch.

### Step 1: Check your branch

```bash
git branch
```

Make sure you are not working on `main`.

### Step 2: Check modified files

```bash
git status
```

### Step 3: Review your changes

```bash
git diff
```

To inspect staged changes:

```bash
git diff --staged
```

### Step 4: Stage your changes

Add all modified files:

```bash
git add .
```

Or add specific files:

```bash
git add src/auth/AuthService.java
```

### Step 5: Commit your changes

```bash
git commit -m "feat: implement user authentication"
```

### Step 6: Push your branch to GitHub

For the first push:

```bash
git push -u origin feature/authentication
```

For subsequent pushes:

```bash
git push
```

Your branch is now available on GitHub.

---

# 5. Git Fetch vs Git Pull

Understanding the difference between these commands is essential when collaborating.

## 5.1 Git Fetch

```bash
git fetch origin
```

Fetch downloads information about the latest remote commits and updates your remote-tracking branches.

**It does NOT automatically modify your current local branch.**

For example:

```bash
git fetch origin
```

Then inspect the remote branches:

```bash
git branch -r
```

Compare your current branch with the remote:

```bash
git log --oneline HEAD..origin/main
```

This shows commits present on remote `main` that are not in your current branch.

## 5.2 Git Pull

```bash
git pull
```

Pull is essentially:

```bash
git fetch
git merge
```

It retrieves remote changes and integrates them into your current branch.

For example, if you are on `main`:

```bash
git switch main
git pull origin main
```

Your local `main` is now updated.

## 5.3 Recommended approach

Before starting a new task:

```bash
git switch main
git pull origin main
git switch -c feature/my-new-feature
```

This ensures your feature branch starts from the latest version of `main`.

---

# 6. Synchronizing Your Feature Branch

One developer may finish and merge a feature while the other is still working.

The second developer must synchronize their branch with the updated base branch.

For example, you are working on:

```text
feature/product-management
```

Meanwhile, your friend has merged a feature into `main`.

First, retrieve the latest remote information:

```bash
git fetch origin
```

Then, while on your feature branch:

```bash
git switch feature/product-management
```

Integrate the latest changes from `main`.

### Option A: Merge

```bash
git merge origin/main
```

This integrates the latest `main` changes into your feature branch.

Advantages:
- Preserves the complete branch history.
- Does not rewrite existing commits.
- Safe for shared branches.

### Option B: Rebase

```bash
git rebase origin/main
```

This replays your feature commits on top of the latest `main`.

Advantages:
- Creates a cleaner, more linear history.
- Avoids unnecessary merge commits.

**Important:** Never rebase a branch that other developers are actively using unless everyone coordinates. Rebasing rewrites commit history.

For beginners, I recommend using `merge` until both developers understand rebasing.

---

# 7. Handling Merge Conflicts

A merge conflict occurs when Git cannot automatically combine changes.

For example:

Developer 1 modifies:

```java
public String getUsername() {
    return "John";
}
```

Developer 2 modifies the same lines:

```java
public String getUsername() {
    return "Alex";
}
```

Git cannot determine which implementation should be kept.

## 7.1 Recognizing a conflict

After running:

```bash
git pull origin main
```

You might receive:

```text
CONFLICT (content): Merge conflict in UserService.java
Automatic merge failed; fix conflicts and then commit the result.
```

Check the conflicting files:

```bash
git status
```

## 7.2 Understanding conflict markers

Open the conflicting file.

You may see:

```java
<<<<<<< HEAD
public String getUsername() {
    return "John";
}
=======
public String getUsername() {
    return "Alex";
}
>>>>>>> origin/main
```

Explanation:

- `<<<<<<< HEAD`: Beginning of your current version.
- `=======`: Separator between the two versions.
- `>>>>>>> origin/main`: End of the incoming version.

## 7.3 Resolving the conflict

There are three possibilities:

**Option 1: Keep your version**

```java
public String getUsername() {
    return "John";
}
```

**Option 2: Keep the incoming version**

```java
public String getUsername() {
    return "Alex";
}
```

**Option 3: Combine both changes**

```java
public String getUsername() {
    return "John and Alex";
}
```

The correct choice depends on the application's requirements.

Do not simply choose one version without understanding the other developer's changes.

## 7.4 Complete the resolution

After editing the file and removing all conflict markers:

Stage the resolved file:

```bash
git add UserService.java
```

If you were performing a merge:

```bash
git commit
```

If you were performing a rebase:

```bash
git rebase --continue
```

Run your tests and inspect the resulting changes.

Finally, push your branch:

```bash
git push
```

## 7.5 Aborting a conflict resolution

If you realize that you made a mistake or want to restart:

For a merge:

```bash
git merge --abort
```

For a rebase:

```bash
git rebase --abort
```

These commands return you to the state before the operation started.

**Important:** If the conflict involves application logic, database migrations, security rules, or API contracts, discuss the correct resolution with your teammate instead of making assumptions.

---

# 8. Pull Requests (PRs)

A Pull Request is a request to integrate your branch into another branch.

It allows your teammate to review your work before merging.

## Recommended process

1. Push your feature branch to GitHub.
2. Open the repository on GitHub.
3. Click `Compare & pull request`.
4. Select the correct base branch (`main` or `develop`).
5. Write a descriptive title and explanation.
6. Request your teammate's review.
7. Wait for approval.
8. Resolve review comments.
9. Run or verify the required tests.
10. Merge the PR.

### Example PR description

```markdown
## Feature: User Authentication

### Changes
- Added user login.
- Implemented password validation.
- Added JWT authentication.
- Updated authentication endpoints.

### Testing
- Tested successful login.
- Tested invalid credentials.
- Tested expired tokens.

### Notes
No database migration required.
```

### Recommended merge strategy

For a small team, choose **Squash and merge** when you want to combine multiple feature commits into one clean commit.

Use regular merge commits when preserving the complete feature branch history is important.

---

# 9. Commit Message Conventions

Use clear and meaningful commit messages.

Recommended format:

```text
type: short description
```

Common types:

| Type | Purpose |
|---|---|
| `feat` | New feature |
| `fix` | Bug fix |
| `docs` | Documentation |
| `style` | Formatting changes |
| `refactor` | Code restructuring |
| `test` | Adding or modifying tests |
| `chore` | Maintenance tasks |

Examples:

```bash
git commit -m "feat: add user registration"
git commit -m "fix: prevent duplicate email registration"
git commit -m "docs: update installation instructions"
git commit -m "refactor: simplify authentication service"
git commit -m "test: add login service tests"
```

Avoid messages such as:

```text
update
changes
final version
fix
test
```

They do not explain what changed.

---

# 10. Best Practices for Two Developers

## 10.1 Never work directly on main

Always create a feature or bugfix branch.

## 10.2 Pull before starting work

```bash
git switch main
git pull origin main
```

Then create your branch.

## 10.3 Communicate about shared files

Before modifying important shared files, communicate with your teammate.

Examples:
- `pom.xml` or `build.gradle`
- `package.json`
- Database configuration
- Security configuration
- Shared models and interfaces
- Application configuration

## 10.4 Avoid working on the same files simultaneously

Divide responsibilities when possible.

Example:

| Developer 1 | Developer 2 |
|---|---|
| Authentication | Product management |
| Login API | Product API |
| Auth frontend | Product frontend |
| Auth tests | Product tests |

This reduces the probability of merge conflicts.

## 10.5 Commit frequently

Do not wait until the entire feature is finished.

Make small commits representing logical changes.

## 10.6 Never push unfinished work to main

Use feature branches and Pull Requests.

## 10.7 Always test before pushing

At minimum:
- Compile the application.
- Run relevant unit tests.
- Verify that existing functionality still works.
- Check that no unnecessary files were added.

## 10.8 Do not commit sensitive information

Never push:
- Passwords.
- API keys.
- Database credentials.
- Private keys.
- JWT secrets.
- Environment files containing secrets.

Use environment variables and local configuration files.

If a secret is accidentally pushed, removing it from the latest commit is not enough. Rotate or revoke the exposed secret immediately.

## 10.9 Use a .gitignore file

Example for a Java / Spring Boot and Angular project:

```gitignore
# Java
*.class
*.jar
*.war
target/
build/

# IntelliJ
.idea/
*.iml

# Eclipse
.project
.classpath
.settings/

# Node / Angular
node_modules/
dist/
.angular/

# Environment variables and secrets
.env
.env.*
!.env.example
application-local.properties

# Logs
*.log

# Operating system
.DS_Store
Thumbs.db

# Temporary files
*.tmp
*.swp
```

Adapt this file to your project. Do not ignore files that the application needs to build or run.

## 10.10 Keep the README updated

Document:
- Project description.
- Technologies used.
- Installation instructions.
- How to run the application.
- Database configuration.
- How to run tests.
- Developer setup requirements.

## 10.11 Agree on coding conventions

Both developers should agree on:
- Naming conventions.
- Folder structure.
- Formatting.
- API response structure.
- Exception handling.
- Database naming.
- Branch naming.
- Commit messages.

## 10.12 Do not use force push casually

Avoid:

```bash
git push --force
```

It can overwrite remote commits and destroy another developer's work.

If you must update a branch after a rebase, and you own that branch, use:

```bash
git push --force-with-lease
```

This is safer because it checks whether the remote branch has changed unexpectedly. Coordinate with your teammate first.

---

# 11. Useful Git Commands Cheat Sheet

| Command | Description |
|---|---|
| `git status` | Check working tree status |
| `git branch` | List local branches |
| `git branch -a` | List all branches |
| `git switch main` | Switch to main |
| `git switch -c feature/name` | Create and switch branch |
| `git add .` | Stage changes |
| `git add file` | Stage a specific file |
| `git commit -m "message"` | Create a commit |
| `git push` | Push current branch |
| `git push -u origin branch` | Push and configure upstream |
| `git fetch origin` | Retrieve remote updates |
| `git pull` | Fetch and integrate changes |
| `git merge branch` | Merge another branch |
| `git rebase branch` | Replay commits on another base |
| `git log --oneline` | View commit history |
| `git diff` | Inspect unstaged changes |
| `git stash` | Temporarily save uncommitted changes |
| `git stash pop` | Restore stashed changes |
| `git remote -v` | List remote repositories |
| `git remote add origin URL` | Add a remote |
| `git remote remove origin` | Remove a remote |
| `git branch -d branch` | Delete a merged local branch |
| `git restore file` | Discard unstaged changes to a file |
| `git reset` | Unstage changes (without discarding them by default) |

---

# 12. Recommended Daily Workflow

Both developers should follow this process every working session.

### When starting work

```bash
# 1. Get the latest repository information
git fetch origin

# 2. Update main
git switch main
git pull origin main

# 3. Switch to your feature branch
git switch feature/my-feature

# 4. Synchronize your feature branch
git merge origin/main
```

### While working

```bash
# 5. Check modifications
git status

# 6. Stage changes
git add .

# 7. Commit changes
git commit -m "feat: implement my feature"

# 8. Push changes
git push
```

### When your feature is finished

1. Push the latest changes.
2. Open a Pull Request on GitHub.
3. Ask your teammate to review the code.
4. Resolve any comments or conflicts.
5. Merge the PR after approval and successful tests.
6. Delete the merged feature branch.

---

# 13. What to Do When Something Goes Wrong

| Situation | Recommended action |
|---|---|
| Forgot which branch you are on | `git branch` |
| Remote branch not visible | `git fetch origin` |
| Push rejected because remote has new commits | Fetch, integrate the remote changes, then push |
| Accidentally modified main | Save your work, create a feature branch, and restore main carefully |
| Merge conflict | Resolve the conflicting files, test, stage and complete the merge |
| Need to temporarily save changes | `git stash` |
| Accidentally staged a file | `git restore --staged file` |
| Want to inspect previous commits | `git log --oneline` |
| Need to undo an already shared commit | `git revert COMMIT_HASH` |
| Want to cancel an unfinished merge | `git merge --abort` |
| Want to cancel an unfinished rebase | `git rebase --abort` |

**Important:** Prefer `git revert` for undoing commits that have already been pushed and shared. Avoid resetting shared branch history.

---

# 14. Team Agreement: Rules Both Developers Must Follow

Before starting the project, both developers should agree on the following:

- [ ] `main` is protected and contains stable code.
- [ ] Each developer works on their own feature branch.
- [ ] No direct pushes to `main`.
- [ ] Every feature is integrated through a Pull Request.
- [ ] Both developers review important changes.
- [ ] Both developers pull the latest changes before starting new work.
- [ ] Commit messages follow the agreed convention.
- [ ] No secrets or credentials are committed.
- [ ] `.gitignore` is configured.
- [ ] Important shared files are discussed before modification.
- [ ] The application is tested before merging.
- [ ] Database migrations are coordinated.
- [ ] The README is kept up to date.

---

# 15. Final Recommended Branch Structure

For your two-developer project, I recommend starting with this simple structure:

```text
main
│
├── feature/authentication
│
├── feature/user-management
│
├── feature/database-design
│
├── feature/product-management
│
├── bugfix/login-validation
│
└── docs/project-documentation
```

You do not need to create all these branches immediately. Create them when the corresponding tasks begin.

**My recommendation:** Start with `main` and feature branches. Introduce a `develop` branch only if your project becomes large enough to require a separate integration and testing stage.

The most important principle is:

**One task = One branch = Multiple logical commits = One Pull Request.**

This keeps your GitHub repository organized, makes collaboration easier, and significantly reduces the risk of losing each other's work.
