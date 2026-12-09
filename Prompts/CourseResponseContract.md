# Mandatory response contract

Return exactly one Markdown document, without a surrounding code fence. The first line must be:

# @0 COURSE GENERATION RESPONSE :

Emit these sections in this exact order:

## @0.1 Status :
Exactly one of: PLAN_READY, CHAPTER_CONTINUES, CHAPTER_COMPLETE.

## @0.2 Chapter :
Integer chapter number. Use 0 for a plan.

## @0.3 Segment :
Integer segment number. Use 0 for a plan; chapter segments start at 1.

## @0.4 Title :
Course title for a plan, or chapter title for a chapter response.

## @0.5 Content :
Pedagogical Markdown. This must be the final section and contains all remaining text.

Rules:
- The status field is authoritative. Never imply completion through prose.
- CHAPTER_CONTINUES means another segment is required; CHAPTER_COMPLETE means the chapter is complete.
- Continuations contain only new content. Never repeat earlier paragraphs or sections.
- Follow the validated plan and chapter order.
- No prose before the header or outside the Content section.
- Keep technical markers out of the pedagogical content.
