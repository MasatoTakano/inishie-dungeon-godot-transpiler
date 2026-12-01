import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.EnumSet;
import java.util.HexFormat;
import java.util.List;
import org.apache.royale.compiler.clients.problems.ProblemFormatter;
import org.apache.royale.compiler.common.ASModifier;
import org.apache.royale.compiler.common.ISourceLocation;
import org.apache.royale.compiler.internal.filespecs.StringFileSpecification;
import org.apache.royale.compiler.internal.parsing.as.ASParser;
import org.apache.royale.compiler.internal.parsing.as.DeferFunctionBody;
import org.apache.royale.compiler.internal.semantics.PostProcessStep;
import org.apache.royale.compiler.internal.tree.as.FileNode;
import org.apache.royale.compiler.internal.tree.as.BaseTypedDefinitionNode;
import org.apache.royale.compiler.internal.workspaces.Workspace;
import org.apache.royale.compiler.problems.ICompilerProblem;
import org.apache.royale.compiler.tree.as.*;
import org.apache.royale.compiler.tree.metadata.IMetaTagNode;

/** 既存AS3パーサーの木を保存する境界。型解決・コード生成は行わない。 */
public final class RoyaleAstBridge {
    private static final Gson JSON = new GsonBuilder().disableHtmlEscaping().create();

    public static void main(String[] args) throws Exception {
        JsonObject request = JsonParser.parseString(Files.readString(Path.of(args[0]))).getAsJsonObject();
        Path root = Path.of(request.get("root").getAsString());
        Path output = Path.of(request.get("output").getAsString());
        Workspace workspace = new Workspace();
        try {
            for (JsonElement entry : request.getAsJsonArray("sources")) {
                String relative = entry.getAsString();
                JsonObject result = parse(root.resolve(relative), relative, workspace);
                Path destination = output.resolve(relative + ".json");
                Files.createDirectories(destination.getParent());
                Files.writeString(destination, JSON.toJson(result) + "\n", StandardCharsets.UTF_8);
            }
        } finally {
            workspace.close();
        }
    }

    private static JsonObject parse(Path path, String relative, Workspace workspace) throws Exception {
        byte[] bytes = Files.readAllBytes(path);
        String text = StandardCharsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(bytes)).toString();
        JsonObject result = new JsonObject();
        result.addProperty("schemaVersion", 1);
        result.addProperty("source", relative);
        result.addProperty("sourceSha256", HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(bytes)));
        // 再生成指紋だけCRLFをLF化する。監査bytesとパーサーへ渡すtextは変更しない。
        result.addProperty("sourceTextSha256", HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256")
            .digest(text.replace("\r\n", "\n").getBytes(StandardCharsets.UTF_8))));
        result.addProperty("sourceByteCount", bytes.length);
        result.addProperty("sourceLineCount", text.lines().count());
        result.addProperty("parser", "Apache Royale Compiler 0.9.12");
        result.addProperty("typeResolution", "declarations-only");
        result.addProperty("functionBodies", "eager");
        // 文字コードを固定した同一の原文を渡す。include は辿らず単一入力の位置を保持する。
        FileNode file = ASParser.parseFile(new StringFileSpecification(path.toString(), text), workspace,
            EnumSet.of(PostProcessStep.CALCULATE_OFFSETS), null, false, true, false,
            List.of(), DeferFunctionBody.DISABLED, null, null);
        JsonArray diagnostics = new JsonArray();
        for (ICompilerProblem problem : file.getProblems()) {
            JsonObject diagnostic = new JsonObject();
            diagnostic.addProperty("code", problem.getClass().getSimpleName());
            diagnostic.addProperty("id", problem.getID());
            diagnostic.addProperty("message", ProblemFormatter.DEFAULT_FORMATTER.format(problem));
            diagnostic.add("position", position(problem));
            diagnostics.add(diagnostic);
        }
        result.add("diagnostics", diagnostics);
        result.addProperty("success", diagnostics.isEmpty());
        result.add("ast", node(file));
        return result;
    }

    private static JsonObject position(ISourceLocation value) {
        JsonObject result = new JsonObject();
        result.addProperty("start", value.getStart());
        result.addProperty("end", value.getEnd());
        result.addProperty("line", oneBased(value.getLine()));
        result.addProperty("column", oneBased(value.getColumn()));
        result.addProperty("endLine", oneBased(value.getEndLine()));
        result.addProperty("endColumn", oneBased(value.getEndColumn()));
        return result;
    }

    private static int oneBased(int value) {
        return value < 0 ? -1 : value + 1;
    }

    private static int childIndex(IASNode parent, IASNode child) {
        for (int i = 0; i < parent.getChildCount(); i++) {
            if (parent.getChild(i) == child) return i;
        }
        return -1;
    }

    private static JsonObject node(IASNode value) {
        JsonObject result = new JsonObject();
        result.addProperty("nodeId", value.getNodeID().name());
        result.addProperty("javaClass", value.getClass().getSimpleName());
        result.add("position", position(value));
        // 特別扱いしないノードも必ず残す。生成器側は対応しないNodeIDを診断する。
        JsonArray children = new JsonArray();
        for (int i = 0; i < value.getChildCount(); i++) children.add(node(value.getChild(i)));
        result.add("children", children);
        if (value instanceof IExpressionNode expression) {
            result.addProperty("parenthesized", expression.hasParenthesis());
        }
        if (value instanceof IIdentifierNode identifier) {
            result.addProperty("name", identifier.getName());
        }
        if (value instanceof IDefinitionNode definition) {
            result.addProperty("name", definition.getName());
            result.addProperty("namespace", definition.getNamespace());
            result.addProperty("nameIndex", childIndex(value, definition.getNameExpressionNode()));
            JsonArray modifiers = new JsonArray();
            for (ASModifier modifier : ASModifier.MODIFIERS) {
                if (definition.hasModifier(modifier)) modifiers.add(modifier.toString());
            }
            result.add("modifiers", modifiers);
            // メタデータはRoyaleの通常childrenとは別の装飾として公開する。
            if (definition.getMetaTags() != null) result.add("metadata", node(definition.getMetaTags()));
        }
        if (value instanceof BaseTypedDefinitionNode typed) {
            result.addProperty("explicitType", typed.hasExplicitType());
        }
        if (value instanceof IVariableNode variable) {
            result.addProperty("declaredType", variable.getVariableType());
            result.addProperty("typeIndex", childIndex(value, variable.getVariableTypeNode()));
            result.addProperty("initializerIndex", childIndex(value, variable.getAssignedValueNode()));
            result.addProperty("const", variable.isConst());
        }
        if (value instanceof IFunctionNode function) {
            result.addProperty("declaredType", function.getReturnType());
            result.addProperty("typeIndex", childIndex(value, function.getReturnTypeNode()));
            result.addProperty("bodyIndex", childIndex(value, function.getScopedNode()));
            result.addProperty("parametersIndex", childIndex(value, function.getParametersContainerNode()));
            result.addProperty("hasBody", function.hasBody());
            result.addProperty("constructor", function.isConstructor());
        }
        if (value instanceof IParameterNode parameter) result.addProperty("rest", parameter.isRest());
        if (value instanceof IClassNode cls) result.addProperty("baseClassIndex", childIndex(value, cls.getBaseClassExpressionNode()));
        if (value instanceof IFunctionCallNode call) {
            result.addProperty("newExpression", call.isNewExpression());
            result.addProperty("calleeIndex", childIndex(value, call.getNameNode()));
            result.addProperty("argumentsIndex", childIndex(value, call.getArgumentsNode()));
        }
        if (value instanceof ILiteralNode literal) {
            result.addProperty("value", literal.getValue());
            result.addProperty("literalType", literal.getLiteralType().name());
        }
        // 正規表現リテラルのフラグ（`/…/g` の `g`）。value はパターンだけを持つので、別の項目として足す（既存の項目は変えない）。
        if (value instanceof IRegExpLiteralNode regex) result.addProperty("regexFlags", regex.getFlagString());
        if (value instanceof IOperatorNode operator) {
            result.addProperty("operator", operator.getOperator().getOperatorText());
            result.addProperty("operatorKind", operator.getOperator().name());
            result.addProperty("expressionType", operator.getExpressionType().name());
        }
        if (value instanceof IImportNode imported) result.addProperty("importName", imported.getImportName());
        if (value instanceof IContainerNode container) result.addProperty("containerType", container.getContainerType().name());
        if (value instanceof IMetaTagNode tag) {
            result.addProperty("tagName", tag.getTagName());
            JsonArray attributes = new JsonArray();
            for (var attribute : tag.getAllAttributes()) {
                JsonObject item = new JsonObject();
                item.addProperty("key", attribute.getKey());
                item.addProperty("value", attribute.getValue());
                attributes.add(item);
            }
            result.add("attributes", attributes);
        }
        return result;
    }
}
