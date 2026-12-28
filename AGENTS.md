# Architecture and development principles

Treat this project as a long-term, evolving codebase rather than a collection of independently implemented features.

Before implementing a new feature, evaluate how it fits into the existing architecture, domain model, and responsibilities of individual components.

- Prioritize sound architectural decisions over quick implementation shortcuts.
- Model domain concepts explicitly rather than representing them through scattered flags, hardcoded values, or special-case conditions.
- Design components with clear responsibilities and well-defined boundaries.
- Maintain a single source of truth for domain definitions, configuration, and business logic.
- Prefer reusable structures and composition over duplicated logic.
- Consider foreseeable extensions when designing a feature. Adding another entity, category, or behavior should ideally require minimal changes to unrelated components.
- If the existing architecture cannot accommodate a new feature cleanly, refactor the relevant parts instead of introducing another workaround.
- Follow idiomatic C# conventions and established software engineering practices.
- Favor readability, maintainability, testability, and correctness over clever implementations.

Do not confuse extensibility with overengineering. Avoid speculative abstractions, unnecessary design patterns, excessive indirection, and complexity that is not justified by the project's current or foreseeable requirements.

For architecturally significant changes:

1. Examine the existing implementation and identify its limitations.
2. Consider the appropriate architectural approach before writing code.
3. Explain the proposed design, its trade-offs, and how it accommodates future extensions.
4. Implement the feature consistently across the relevant layers.
5. Verify that existing functionality remains intact.

Do not blindly preserve existing architectural decisions just because they are already implemented. Challenge them when necessary and explain why a different approach would be better.

Act as an engineering partner responsible for the overall quality and consistency of the codebase, not merely as a code generator executing individual requests.
