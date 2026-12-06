"""原作の使用の集計（AS3機械変換の完成・段1 Task 1）。

frontend の全ソースの AST（`frontend.py survey` の出力）を読み、Flash・組込みの型ごとの使われるメンバー・構築・静的メンバー、言語の構文の
件数、private の重なり、匿名関数の `this` などを数えて、資料（Markdown）と機械可読の JSON を作る。対象は `mx/` を除く全ファイル。

型の解決は宣言型だけを使う（ローカル・引数・フィールド・メソッドの戻りの宣言型と、下の API の宣言の表）。式の値を追う推論はしない。
同じ入力から同じ出力になる（日付・時間は入れない）。数え方の定義と限界は、出力の資料の「定義と限界」の節。

使い方（作業ツリーのルートで）:
    py tools/As3Transpiler/usage_survey.py                 # 原作を fresh に解析して集計する
    py tools/As3Transpiler/usage_survey.py --corpus <dir>  # 保存済みの survey の出力を集計する（再解析しない）
"""

import argparse
import json
import sys
import tempfile
from collections import Counter, defaultdict
from pathlib import Path

from frontend.frontend import DEFAULT_CACHE, survey as run_survey

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCES = ROOT / "ffdec_export/script/scripts"
DOC_MD = ROOT / "docs/superpowers/references/2026-11-30-as3-usage-survey.md"
DOC_JSON = ROOT / "docs/superpowers/references/2026-11-30-as3-usage-survey.json"
DEFERRED = {"AccessClass.as"}
ASSET_BASES = {"BitmapData", "MovieClip", "Sound"}

# 最上位（パッケージなし）の組込みの型。AS3 の言語仕様の最上位のクラス。
BUILTIN_TYPES = {
    "int", "uint", "Number", "Boolean", "String", "Object", "Array", "Function", "Class", "void", "*", "Vector", "Math", "Date", "RegExp",
    "XML", "XMLList", "Namespace", "QName", "Error", "TypeError", "RangeError", "ReferenceError", "ArgumentError", "SecurityError",
    "EvalError", "SyntaxError", "URIError", "VerifyError", "DefinitionError",
}
# Flash のクラスのパッケージ（単純名 → パッケージ）。ワイルドカード import（`flash.display.*` ほか）の中身を決めるための、playerglobal の
# 公開の宣言の写し。原作に出た名前だけを載せる。載っていない名前は「解決できない型の名前」に出る。
FLASH_PACKAGES = {
    "flash.display": [
        "Bitmap", "BitmapData", "BlendMode", "DisplayObject", "DisplayObjectContainer", "Graphics", "InteractiveObject", "Loader",
        "LoaderInfo", "MovieClip", "Shape", "SimpleButton", "Sprite", "Stage", "StageAlign", "StageDisplayState", "StageQuality",
        "StageScaleMode", "PixelSnapping", "BitmapDataChannel", "GradientType", "SpreadMethod",
    ],
    "flash.events": [
        "Event", "EventDispatcher", "FocusEvent", "IOErrorEvent", "KeyboardEvent", "MouseEvent", "ProgressEvent", "SecurityErrorEvent",
        "TextEvent", "TimerEvent", "HTTPStatusEvent", "ErrorEvent", "NetStatusEvent", "ContextMenuEvent", "FullScreenEvent",
    ],
    "flash.filters": ["BlurFilter", "ColorMatrixFilter", "DropShadowFilter", "GlowFilter", "BitmapFilterQuality"],
    "flash.geom": ["ColorTransform", "Matrix", "Point", "Rectangle", "Transform"],
    "flash.media": ["Sound", "SoundChannel", "SoundMixer", "SoundTransform"],
    "flash.net": [
        "SharedObject", "URLLoader", "URLLoaderDataFormat", "URLRequest", "URLRequestMethod", "URLVariables", "URLRequestHeader",
        "LocalConnection", "FileReference",
    ],
    "flash.system": ["Capabilities", "IME", "IMEConversionMode", "Security", "System", "ApplicationDomain", "LoaderContext"],
    "flash.text": [
        "Font", "TextField", "TextFieldAutoSize", "TextFieldType", "TextFormat", "TextFormatAlign", "AntiAliasType", "GridFitType",
        "TextLineMetrics",
    ],
    "flash.ui": ["Keyboard", "Mouse", "MouseCursor", "ContextMenu", "ContextMenuItem"],
    "flash.utils": ["ByteArray", "Dictionary", "Timer", "Endian"],
    "flash.external": ["ExternalInterface"],
    "mx.utils": ["Base64Decoder", "Base64Encoder"],
}
FLASH_TYPE_PACKAGE = {name: package for package, names in FLASH_PACKAGES.items() for name in names}
# パッケージの関数（import した名前で解決する）。
PACKAGE_FUNCTIONS = {
    "flash.utils": ["getTimer", "escapeMultiByte", "unescapeMultiByte", "getDefinitionByName", "getQualifiedClassName", "setTimeout",
                    "clearTimeout", "setInterval", "clearInterval"],
    "flash.net": ["navigateToURL", "sendToURL"],
    "flash.system": ["fscommand"],
}
FUNCTION_PACKAGE = {name: package for package, names in PACKAGE_FUNCTIONS.items() for name in names}
# 最上位の関数と定数（AS3 の言語仕様の最上位）。
GLOBAL_FUNCTIONS = {
    "trace": "void", "parseInt": "Number", "parseFloat": "Number", "isNaN": "Boolean", "isFinite": "Boolean", "escape": "String",
    "unescape": "String", "encodeURI": "String", "encodeURIComponent": "String", "decodeURI": "String", "decodeURIComponent": "String",
}
GLOBAL_CONSTANTS = {"undefined": None, "NaN": "Number", "Infinity": "Number"}
PACKAGE_FUNCTION_TYPES = {"getTimer": "int", "escapeMultiByte": "String", "unescapeMultiByte": "String", "navigateToURL": "void"}

# Flash の型の継承（API の宣言の表を引くときに基底へたどる。playerglobal の公開の宣言の写し）。
FLASH_BASES = {
    "MovieClip": "Sprite", "Sprite": "DisplayObjectContainer", "Stage": "DisplayObjectContainer", "Loader": "DisplayObjectContainer",
    "DisplayObjectContainer": "InteractiveObject", "TextField": "InteractiveObject", "SimpleButton": "InteractiveObject",
    "InteractiveObject": "DisplayObject", "Bitmap": "DisplayObject", "Shape": "DisplayObject", "DisplayObject": "EventDispatcher",
    "LoaderInfo": "EventDispatcher", "Sound": "EventDispatcher", "SoundChannel": "EventDispatcher", "URLLoader": "EventDispatcher",
    "SharedObject": "EventDispatcher", "Timer": "EventDispatcher", "MouseEvent": "Event", "KeyboardEvent": "Event", "TimerEvent": "Event",
    "ProgressEvent": "Event", "TextEvent": "Event", "ErrorEvent": "TextEvent", "IOErrorEvent": "ErrorEvent",
    "SecurityErrorEvent": "ErrorEvent", "FocusEvent": "Event", "HTTPStatusEvent": "Event",
}
NUMERIC = {"int", "uint", "Number"}
# API の宣言の表（型 → メンバー → プロパティの型かメソッドの戻りの型）。受け手の鎖の途中に出たメンバーだけを、playerglobal の公開の
# 宣言から写した。ここに無いメンバーの結果は「型が決まらない」と数える（資料の「受け手の型が決まらない理由」に `API:型.名前` で出る）。
# `@T` は Vector の要素型、`@V` は受け手の Vector 型そのもの。
API_TYPES = {
    "Array": {
        "length": "uint", "concat": "Array", "slice": "Array", "splice": "Array", "reverse": "Array", "sort": "Array", "sortOn": "Array",
        "join": "String", "toString": "String", "indexOf": "int", "lastIndexOf": "int", "push": "uint", "unshift": "uint", "pop": "*",
        "shift": "*",
    },
    "Vector": {
        "length": "uint", "fixed": "Boolean", "concat": "@V", "slice": "@V", "splice": "@V", "reverse": "@V", "sort": "@V", "join": "String",
        "toString": "String", "indexOf": "int", "lastIndexOf": "int", "push": "uint", "unshift": "uint", "pop": "@T", "shift": "@T",
    },
    "String": {
        "length": "int", "charAt": "String", "charCodeAt": "Number", "concat": "String", "indexOf": "int", "lastIndexOf": "int",
        "replace": "String", "slice": "String", "split": "Array", "substr": "String", "substring": "String", "toLowerCase": "String",
        "toUpperCase": "String", "toString": "String", "match": "Array", "search": "int",
    },
    "Number": {"toString": "String", "toFixed": "String", "toPrecision": "String"},
    "int": {"toString": "String", "toFixed": "String"},
    "uint": {"toString": "String", "toFixed": "String"},
    "Boolean": {"toString": "String"},
    "Date": {"getTime": "Number", "toString": "String", "getFullYear": "Number", "getMonth": "Number", "getDate": "Number",
             "getHours": "Number", "getMinutes": "Number", "getSeconds": "Number", "getMilliseconds": "Number", "time": "Number",
             "fullYear": "Number", "month": "Number", "date": "Number", "hours": "Number", "minutes": "Number", "seconds": "Number",
             "day": "Number", "getDay": "Number"},
    "XML": {"toString": "String", "toXMLString": "String", "children": "XMLList", "child": "XMLList", "attribute": "XMLList",
            "attributes": "XMLList", "elements": "XMLList", "length": "int", "name": "Object", "appendChild": "XML", "copy": "XML",
            "parent": "*", "text": "XMLList", "descendants": "XMLList"},
    "XMLList": {"toString": "String", "toXMLString": "String", "children": "XMLList", "child": "XMLList", "attribute": "XMLList",
                "attributes": "XMLList", "elements": "XMLList", "length": "int", "text": "XMLList", "descendants": "XMLList"},
    "RegExp": {"exec": "Object", "test": "Boolean", "lastIndex": "int", "source": "String"},
    "Error": {"message": "String", "name": "String", "errorID": "int", "getStackTrace": "String", "toString": "String"},
    "BitmapData": {"rect": "Rectangle", "width": "int", "height": "int", "clone": "BitmapData", "transparent": "Boolean",
                   "getPixel": "uint", "getPixel32": "uint", "getColorBoundsRect": "Rectangle", "getPixels": "ByteArray",
                   "getVector": "Vector.<uint>", "hitTest": "Boolean"},
    "Bitmap": {"bitmapData": "BitmapData", "smoothing": "Boolean", "pixelSnapping": "String"},
    "DisplayObject": {
        "x": "Number", "y": "Number", "z": "Number", "width": "Number", "height": "Number", "scaleX": "Number", "scaleY": "Number",
        "rotation": "Number", "alpha": "Number", "visible": "Boolean", "mouseX": "Number", "mouseY": "Number", "name": "String",
        "parent": "DisplayObjectContainer", "root": "DisplayObject", "stage": "Stage", "transform": "Transform", "mask": "DisplayObject",
        "loaderInfo": "LoaderInfo", "blendMode": "String", "filters": "Array", "scrollRect": "Rectangle", "cacheAsBitmap": "Boolean",
        "getBounds": "Rectangle", "getRect": "Rectangle", "globalToLocal": "Point", "localToGlobal": "Point", "hitTestPoint": "Boolean",
        "hitTestObject": "Boolean",
    },
    "InteractiveObject": {"mouseEnabled": "Boolean", "tabEnabled": "Boolean", "doubleClickEnabled": "Boolean"},
    "DisplayObjectContainer": {
        "numChildren": "int", "mouseChildren": "Boolean", "addChild": "DisplayObject", "addChildAt": "DisplayObject",
        "removeChild": "DisplayObject", "removeChildAt": "DisplayObject", "getChildAt": "DisplayObject", "getChildByName": "DisplayObject",
        "getChildIndex": "int", "contains": "Boolean",
    },
    "Sprite": {"graphics": "Graphics", "buttonMode": "Boolean", "useHandCursor": "Boolean", "hitArea": "Sprite"},
    "Shape": {"graphics": "Graphics"},
    "MovieClip": {"currentFrame": "int", "totalFrames": "int", "framesLoaded": "int", "currentLabel": "String"},
    "Stage": {"stageWidth": "int", "stageHeight": "int", "frameRate": "Number", "focus": "InteractiveObject", "quality": "String",
              "scaleMode": "String", "align": "String", "displayState": "String"},
    "Loader": {"contentLoaderInfo": "LoaderInfo", "content": "DisplayObject"},
    "LoaderInfo": {"bytesLoaded": "uint", "bytesTotal": "uint", "content": "DisplayObject", "loader": "Loader", "url": "String",
                   "parameters": "Object", "width": "int", "height": "int"},
    "Transform": {"colorTransform": "ColorTransform", "matrix": "Matrix", "concatenatedMatrix": "Matrix"},
    "Point": {"x": "Number", "y": "Number", "length": "Number", "clone": "Point", "add": "Point", "subtract": "Point"},
    "Rectangle": {
        "x": "Number", "y": "Number", "width": "Number", "height": "Number", "left": "Number", "right": "Number", "top": "Number",
        "bottom": "Number", "topLeft": "Point", "bottomRight": "Point", "size": "Point", "clone": "Rectangle", "intersection": "Rectangle",
        "union": "Rectangle", "intersects": "Boolean", "contains": "Boolean", "containsPoint": "Boolean", "isEmpty": "Boolean",
    },
    "Matrix": {"a": "Number", "b": "Number", "c": "Number", "d": "Number", "tx": "Number", "ty": "Number", "clone": "Matrix"},
    "ColorTransform": {"color": "uint", "redMultiplier": "Number", "greenMultiplier": "Number", "blueMultiplier": "Number",
                       "alphaMultiplier": "Number", "redOffset": "Number", "greenOffset": "Number", "blueOffset": "Number",
                       "alphaOffset": "Number"},
    "TextField": {"text": "String", "htmlText": "String", "length": "int", "textWidth": "Number", "textHeight": "Number",
                  "defaultTextFormat": "TextFormat", "type": "String", "maxChars": "int", "numLines": "int", "getTextFormat": "TextFormat"},
    "TextFormat": {"font": "String", "size": "Object", "color": "Object", "align": "String"},
    "Sound": {"play": "SoundChannel", "length": "Number", "bytesLoaded": "uint", "bytesTotal": "int"},
    "SoundChannel": {"soundTransform": "SoundTransform", "position": "Number"},
    "SoundTransform": {"volume": "Number", "pan": "Number"},
    "SharedObject": {"data": "Object", "flush": "String", "size": "uint"},
    "URLLoader": {"data": "*", "dataFormat": "String", "bytesLoaded": "uint", "bytesTotal": "uint"},
    "URLRequest": {"url": "String", "method": "String", "data": "Object", "contentType": "String", "requestHeaders": "Array"},
    "URLVariables": {"toString": "String"},
    "Event": {"type": "String", "target": "Object", "currentTarget": "Object", "bubbles": "Boolean"},
    "MouseEvent": {"localX": "Number", "localY": "Number", "stageX": "Number", "stageY": "Number", "delta": "int",
                   "buttonDown": "Boolean"},
    "KeyboardEvent": {"keyCode": "uint", "charCode": "uint", "shiftKey": "Boolean", "ctrlKey": "Boolean", "altKey": "Boolean"},
    "ProgressEvent": {"bytesLoaded": "Number", "bytesTotal": "Number"},
    "TextEvent": {"text": "String"},
    "ByteArray": {"length": "uint", "position": "uint", "bytesAvailable": "uint", "endian": "String", "readUTFBytes": "String",
                  "readUTF": "String", "readByte": "int", "readUnsignedByte": "uint", "readInt": "int", "readUnsignedInt": "uint",
                  "readShort": "int", "readUnsignedShort": "uint", "readDouble": "Number", "readFloat": "Number", "readBoolean": "Boolean",
                  "readMultiByte": "String", "readObject": "*", "toString": "String"},
    "Timer": {"currentCount": "int", "delay": "Number", "repeatCount": "int", "running": "Boolean"},
    "Base64Encoder": {"toString": "String", "flush": "String", "drain": "String"},
    "Base64Decoder": {"toByteArray": "ByteArray", "flush": "ByteArray", "drain": "ByteArray"},
}
# 結果を持たない（void の）メンバーと、型の表を足すまでもないメンバーの宣言（型 → 名前）。API_TYPES と合わせて「API に宣言のある名前」を
# 決める。dynamic な型と、入力のクラスを通して数える Flash の基底では、ここにも API_TYPES にもない名前を API のメンバーと数えない。
API_VOID = {
    "EventDispatcher": ["addEventListener", "removeEventListener", "dispatchEvent", "hasEventListener", "willTrigger"],
    "InteractiveObject": ["contextMenu", "focusRect", "tabIndex"],
    "DisplayObjectContainer": ["setChildIndex", "swapChildren", "swapChildrenAt", "tabChildren"],
    "Sprite": ["startDrag", "stopDrag", "soundTransform"],
    "MovieClip": ["gotoAndPlay", "gotoAndStop", "stop", "play", "nextFrame", "prevFrame", "addFrameScript", "enabled"],
    "Array": ["every", "filter", "forEach", "map", "some", "toLocaleString", "insertAt", "removeAt"],
    "Object": ["constructor", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable", "setPropertyIsEnumerable", "toString",
               "toLocaleString", "valueOf"],
    "Date": ["setTime", "setFullYear", "setMonth", "setDate", "setHours", "setMinutes", "setSeconds", "setMilliseconds", "valueOf",
             "toLocaleString", "toDateString", "toTimeString", "toUTCString", "getTimezoneOffset", "getUTCFullYear", "getUTCMonth",
             "getUTCDate", "getUTCHours", "getUTCMinutes", "getUTCSeconds", "getUTCMilliseconds", "getUTCDay"],
    "RegExp": ["global", "ignoreCase", "multiline", "dotall", "extended"],
    "XML": ["attribute", "childIndex", "comments", "contains", "hasComplexContent", "hasSimpleContent", "insertChildAfter",
            "insertChildBefore", "localName", "namespace", "nodeKind", "normalize", "prependChild", "processingInstructions", "replace",
            "setChildren", "setLocalName", "setName", "setNamespace", "valueOf", "hasOwnProperty"],
    "XMLList": ["contains", "hasComplexContent", "hasSimpleContent", "normalize", "parent", "valueOf", "hasOwnProperty", "copy"],
    "URLVariables": ["decode"],
    "Function": ["call", "apply", "length", "prototype"],
    "Error": [],
}
# AS3 で dynamic と宣言されている API の型（実体ごとに追加の名前を持てる）。
DYNAMIC_API_TYPES = {"Object", "Array", "Date", "Error", "RegExp", "XML", "XMLList", "URLVariables", "MovieClip", "Function", "Dictionary"}

# 静的メンバーの宣言の表（型 → メンバー → 型）。`*` は、その型の載っていない静的メンバーの既定（Math は Number、定数のクラスは String）。
API_STATIC_TYPES = {
    "Math": {"*": "Number"},
    "String": {"fromCharCode": "String"},
    "Number": {"*": "Number"},
    "int": {"*": "int"},
    "uint": {"*": "uint"},
    "BlendMode": {"*": "String"},
    "Event": {"*": "String"},
    "MouseEvent": {"*": "String"},
    "KeyboardEvent": {"*": "String"},
    "Keyboard": {"*": "uint"},
    "SharedObject": {"getLocal": "SharedObject"},
    "Capabilities": {"version": "String", "playerType": "String", "os": "String", "language": "String", "isDebugger": "Boolean",
                     "screenResolutionX": "Number", "screenResolutionY": "Number"},
    "StageScaleMode": {"*": "String"}, "StageAlign": {"*": "String"}, "StageQuality": {"*": "String"},
    "StageDisplayState": {"*": "String"}, "TextFieldType": {"*": "String"}, "TextFieldAutoSize": {"*": "String"},
    "TextFormatAlign": {"*": "String"}, "URLRequestMethod": {"*": "String"}, "URLLoaderDataFormat": {"*": "String"},
    "MouseCursor": {"*": "String"}, "IMEConversionMode": {"*": "String"}, "PixelSnapping": {"*": "String"},
    "Mouse": {"cursor": "String"}, "IME": {"enabled": "Boolean", "conversionMode": "String"},
}

ASSIGN_COMPOUND = {
    "Op_AddAssignID", "Op_SubtractAssignID", "Op_MultiplyAssignID", "Op_DivideAssignID", "Op_ModuloAssignID", "Op_BitwiseAndAssignID",
    "Op_BitwiseOrAssignID", "Op_BitwiseXorAssignID", "Op_LeftShiftAssignID", "Op_RightShiftAssignID", "Op_UnsignedRightShiftAssignID",
    "Op_LogicalAndAssignID", "Op_LogicalOrAssignID",
}
INCREMENTS = {"Op_PreIncrID", "Op_PreDecrID", "Op_PostIncrID", "Op_PostDecrID"}
ARITHMETIC = {
    "Op_SubtractID", "Op_MultiplyID", "Op_DivideID", "Op_ModuloID", "Op_BitwiseAndID", "Op_BitwiseOrID", "Op_BitwiseXorID",
    "Op_LeftShiftID", "Op_RightShiftID", "Op_UnsignedRightShift", "Op_BitwiseNotID",
} | (ASSIGN_COMPOUND - {"Op_AddAssignID", "Op_LogicalAndAssignID", "Op_LogicalOrAssignID"}) | INCREMENTS
BOOLEAN_OPS = {
    "Op_EqualID", "Op_NotEqualID", "Op_StrictEqualID", "Op_StrictNotEqualID", "Op_LessThanID", "Op_LessThanEqualsID", "Op_GreaterThanID",
    "Op_GreaterThanEqualsID", "Op_LogicalNotID", "Op_IsID", "Op_InID", "Op_InstanceOfID", "Op_DeleteID",
}
LITERAL_TYPES = {
    "LiteralIntegerID": "int", "LiteralIntegerZeroID": "int", "LiteralUintID": "uint", "LiteralDoubleID": "Number",
    "LiteralStringID": "String", "LiteralBooleanID": "Boolean", "ArrayLiteralID": "Array", "ObjectLiteralExpressionID": "Object",
    "LiteralRegexID": "RegExp", "LiteralXMLID": "XML",
}


def children_of(node, container_index):
    index = node.get(container_index, -1)
    return node["children"][index]["children"] if index >= 0 else []


def line_of(node):
    return node["position"].get("line", -1)


class ClassInfo:
    def __init__(self, source, node, imports):
        self.source = source
        self.node = node
        self.name = node["name"]
        base = node["children"][node["baseClassIndex"]] if node.get("baseClassIndex", -1) >= 0 else None
        self.base = base["name"] if base else None
        self.dynamic = "dynamic" in node.get("modifiers", [])
        self.imports = imports
        self.embed = [
            {a["key"]: a["value"] for a in tag.get("attributes", [])}
            for tags in node["children"] if tags["nodeId"] == "MetaTagsID"
            for tag in tags["children"] if tag.get("tagName") == "Embed"
        ]
        body = next(child for child in node["children"] if child["nodeId"] == "BlockID")
        self.fields, self.methods, self.constructor = {}, {}, None
        for member in body["children"]:
            if member["nodeId"] == "VariableID":
                self.fields[member["name"]] = member
            elif member["nodeId"] == "FunctionID":
                if member.get("constructor"):
                    self.constructor = member
                else:
                    self.methods[member["name"]] = member
        self.kind = "Logic"

    def is_asset(self):
        if not self.embed or self.base not in ASSET_BASES or self.fields or self.methods or self.constructor is None:
            return False
        body = self.constructor["children"][self.constructor["bodyIndex"]]["children"]
        if len(body) != 1 or body[0]["nodeId"] != "FunctionCallID" or body[0]["children"][body[0]["calleeIndex"]]["nodeId"] != "SuperID":
            return False
        parameters = [p["name"] for p in children_of(self.constructor, "parametersIndex")]
        arguments = [a.get("name") if a["nodeId"] == "IdentifierID" else None for a in children_of(body[0], "argumentsIndex")]
        return parameters == arguments


def declared(node):
    """宣言型。注釈なしは `*`。"""
    return node.get("declaredType") or "*"


class Survey:
    def __init__(self):
        self.classes = {}
        self.node_ids = Counter()
        self.files = []
        # 型 → メンバー → {read, write, call, viaSubclass, argCounts}
        self.instance = defaultdict(lambda: defaultdict(lambda: {"read": 0, "write": 0, "call": 0, "viaSubclass": 0, "argCounts": Counter()}))
        self.static = defaultdict(lambda: defaultdict(lambda: {"read": 0, "write": 0, "call": 0, "argCounts": Counter()}))
        self.constructors = defaultdict(Counter)
        self.super_calls = defaultdict(Counter)
        self.type_refs = defaultdict(Counter)       # 型 → 使い方（宣言型・基底・キャスト・is・as・クラス値）→ 件数
        self.unresolved_types = Counter()
        self.vector_elements = defaultdict(Counter)  # 要素型 → 使い方 → 件数
        self.globals = defaultdict(lambda: {"read": 0, "call": 0, "argCounts": Counter()})
        self.dynamic_names = defaultdict(lambda: {"read": 0, "write": 0, "call": 0, "argCounts": Counter()})
        self.dynamic_reasons = Counter()
        self.index_receivers = Counter()
        self.member_total = 0
        self.member_typed = 0
        self.unresolved_bare = Counter()
        self.undeclared_members = Counter()
        self.casts = Counter()
        self.class_values = Counter()
        self.locations = defaultdict(list)
        self.counts = Counter()
        self.default_values = Counter()
        self.catch_types = Counter()
        self.invoke_callees = Counter()
        self.dynamic_new = Counter()
        self.anonymous = Counter()
        self.odd_member_shapes = Counter()
        self.constructor_compares = Counter()
        # dynamic な API の型の、API に宣言のない名前（実体ごとの追加の名前）。型 → 名前 → 件数の組
        self.dynamic_props = defaultdict(lambda: defaultdict(lambda: {"read": 0, "write": 0, "call": 0, "viaSubclass": 0, "argCounts": Counter()}))
        # dynamic でない Flash の基底を持つ入力のクラスの中の、入力にも API にも宣言のない名前。(ファイル, 名前) → 件数
        self.undeclared_via_base = Counter()

    # ---- 宣言 ----
    def load(self, corpus):
        manifest = json.loads((corpus / "source-manifest.json").read_text(encoding="utf-8"))
        asts = {}
        for entry in manifest:
            source = entry["source"]
            if source.startswith("mx/"):
                continue
            result = json.loads((corpus / "ast" / (source + ".json")).read_text(encoding="utf-8"))
            if not result["success"]:
                raise ValueError(f"構文解析に失敗した入力があります: {source}")
            asts[source] = result["ast"]
            self.files.append(entry)
        for source, ast in asts.items():
            imports = []
            for node in walk(ast):
                if node["nodeId"] == "ImportID":
                    imports.append(node["importName"])
            for node in walk(ast):
                if node["nodeId"] == "ClassID":
                    if node["name"] in self.classes:
                        raise ValueError(f"クラス名が重なっています: {node['name']}")
                    self.classes[node["name"]] = ClassInfo(source, node, imports)
                elif node["nodeId"] == "InterfaceID":
                    raise ValueError(f"interface は対象外です: {source}")
        for info in self.classes.values():
            info.kind = "Deferred" if info.source in DEFERRED else "Asset" if info.is_asset() else "Logic"
        return asts

    def chain(self, name):
        """入力のクラスの継承の鎖（自分から基底へ）と、鎖の先の入力でない基底の名前。"""
        result = []
        while name in self.classes:
            info = self.classes[name]
            result.append(info)
            name = info.base
        return result, name

    def find_member(self, class_name, member):
        infos, external = self.chain(class_name)
        for info in infos:
            if member in info.fields:
                return ("field", info, info.fields[member]), external
            if member in info.methods:
                return ("method", info, info.methods[member]), external
        return None, external

    # ---- 型の名前 ----
    def type_kind(self, name):
        if name is None:
            return "unknown"
        if name.startswith("Vector.<"):
            return "vector"
        if name in self.classes:
            return "input"
        if name in BUILTIN_TYPES:
            return "builtin"
        if name in FLASH_TYPE_PACKAGE:
            return "flash"
        return "unknown"

    def reference_type(self, name, usage, info):
        """型の名前の使用を1件数える。Vector は要素型もたどる。"""
        if name.startswith("Vector.<"):
            element = name[len("Vector.<"):-1]
            self.vector_elements[element][usage] += 1
            self.type_refs["Vector"][usage] += 1
            self.reference_type(element, "Vector の要素型", info)
            return
        kind = self.type_kind(name)
        if kind == "unknown":
            self.unresolved_types[name] += 1
            return
        if kind == "flash":
            package = FLASH_TYPE_PACKAGE[name]
            if package + "." + name not in info.imports and package + ".*" not in info.imports:
                self.unresolved_types[f"{name}（{info.source} が {package} を import していない）"] += 1
        if kind != "input":
            self.type_refs[name][usage] += 1

    def api_known(self, owner, member):
        """API の宣言の表（型の表と void の表）に名前があるか。基底へたどる。表が網羅しているのは、dynamic な型と、入力のクラスを
        通す基底の分だけ（flash_member がこの2つの場合だけ、表にない名前を API のメンバーから外す）。"""
        if owner.startswith("Vector.<") or owner == "Vector":
            return True
        while owner is not None:
            if member in API_TYPES.get(owner, {}) or member in API_VOID.get(owner, []):
                return True
            owner = FLASH_BASES.get(owner)
        return False

    def flash_member(self, walker, owner, name, kind, nargs, via):
        """API の型のメンバーの使用を数える。dynamic な受け手の宣言のない名前と、基底を通した宣言のない名前は別の表へ。
        via は、受け手の静的な型の入力のクラス（API の型を直接の受け手にしたときは None）。AS3 の dynamic は継承されないので、
        入力のクラスを通した宣言のない名前を「追加の名前」に数えるのは、そのクラス自身が dynamic と宣言されているときだけ
        （基底が dynamic な MovieClip でも、dynamic でない派生の宣言のない名前は §8 に出す）。
        戻りは、API のメンバーとして数えたか。dynamic でない型を直接の受け手にした名前は、表になくても API のメンバーと数える
        （原作のコンパイルが通っている）。"""
        known = self.api_known(owner, name)
        dynamic = via.dynamic if via is not None else owner in DYNAMIC_API_TYPES
        if not known and dynamic:
            entry = self.dynamic_props[owner][name]
        elif not known and via is not None:
            self.undeclared_via_base[(walker.info.source, name)] += 1
            return False
        else:
            entry = self.instance[owner][name]
        walker.bump(entry, kind, nargs)
        if via is not None:
            entry["viaSubclass"] += 1
        return known or not dynamic

    def api_type(self, owner, member, static=False):
        """API の宣言の表を引く。無ければ None。"""
        if static:
            table = API_STATIC_TYPES.get(owner, {})
            return table.get(member, table.get("*"))
        if owner.startswith("Vector.<"):
            found = API_TYPES["Vector"].get(member)
            return owner[len("Vector.<"):-1] if found == "@T" else owner if found == "@V" else found
        while owner is not None:
            found = API_TYPES.get(owner, {}).get(member)
            if found is not None:
                return found
            owner = FLASH_BASES.get(owner)
        return None


def walk(node):
    yield node
    for child in node["children"]:
        yield from walk(child)


class FunctionWalker:
    """1つの関数（メソッド・コンストラクター・匿名関数）の本体を歩く。"""

    def __init__(self, survey, info, function, outer=None):
        self.s = survey
        self.info = info
        self.function = function
        self.outer = outer
        self.anonymous = outer is not None
        self.locals = {}
        for parameter in children_of(function, "parametersIndex"):
            self.locals[parameter["name"]] = declared(parameter)
        body = function["children"][function["bodyIndex"]] if function.get("bodyIndex", -1) >= 0 else None
        self.body = body
        if body is not None:
            self.collect_locals(body)

    def collect_locals(self, node):
        for child in node["children"]:
            if child["nodeId"] == "AnonymousFunctionID":
                continue
            if child["nodeId"] in ("VariableID", "ArgumentID"):
                self.locals[child["name"]] = declared(child)
            self.collect_locals(child)

    def lookup_local(self, name):
        walker = self
        while walker is not None:
            if name in walker.locals:
                return walker.locals[name]
            walker = walker.outer
        return None

    # ---- 文脈 ----
    @staticmethod
    def usage_kind(node, parent):
        if parent is None:
            return "read", 0
        pid = parent["nodeId"]
        if pid == "FunctionCallID" and not parent.get("newExpression") and parent["children"][parent["calleeIndex"]] is node:
            return "call", len(children_of(parent, "argumentsIndex"))
        if pid == "Op_AssignId" and parent["children"][0] is node:
            return "write", 0
        if (pid in ASSIGN_COMPOUND or pid in INCREMENTS) and parent["children"][0] is node:
            return "readwrite", 0
        if pid == "Op_DeleteID":
            return "delete", 0
        return "read", 0

    @staticmethod
    def bump(entry, kind, nargs):
        if kind == "call":
            entry["call"] += 1
            entry["argCounts"][nargs] += 1
        elif kind == "readwrite":
            entry["read"] += 1
            entry["write"] += 1
        elif kind == "delete":
            entry["write"] += 1
        else:
            entry[kind] += 1

    def where(self, node):
        return f"{self.info.source}:{line_of(node)}"

    # ---- 歩く ----
    def run(self):
        for parameter in children_of(self.function, "parametersIndex"):
            self.s.reference_type(declared(parameter), "引数の宣言型", self.info)
            if parameter["nodeId"] == "ArgumentRestID" or parameter.get("rest"):
                self.s.counts["可変長の引数（...rest）"] += 1
                self.s.locations["可変長の引数（...rest）"].append(self.where(parameter))
            initializer = parameter.get("initializerIndex", -1)
            if initializer >= 0:
                value = parameter["children"][initializer]
                text = value["nodeId"] + (f"（{value.get('value', value.get('name', ''))}）" if value["nodeId"] in ("LiteralNullID", "LiteralBooleanID", "IdentifierID") else "")
                self.s.default_values[text] += 1
                self.type_of(value, parameter)
        if not self.function.get("constructor"):
            self.s.reference_type(declared(self.function), "戻りの宣言型", self.info)
        if self.body is not None:
            self.statement(self.body, self.function)

    def statement(self, node, parent):
        """式でないノードは子へ降り、式は type_of へ渡す。"""
        nid = node["nodeId"]
        if nid == "VariableID":
            self.s.reference_type(declared(node), "ローカルの宣言型", self.info)
            initializer = node.get("initializerIndex", -1)
            if initializer >= 0:
                self.type_of(node["children"][initializer], node)
            return
        if nid == "CatchID":
            argument = node["children"][0]
            self.s.catch_types[declared(argument)] += 1
            self.s.reference_type(declared(argument), "catch の宣言型", self.info)
            self.s.locations["try/catch"].append(self.where(node))
            for child in node["children"][1:]:
                self.statement(child, node)
            return
        if nid in ("BlockID", "IfStatementID", "ConditionalID", "ElseID", "WhileLoopID", "ForLoopID", "ForEachLoopID", "TryID", "FinallyID",
                   "ReturnStatementID", "ContainerID", "SwitchID", "DefaultID", "DoWhileLoopID", "ThrowsStatementID", "VariableExpressionID",
                   "TerminalID", "LabledStatementID"):
            if nid == "ForLoopID" and node["children"][0]["children"] and node["children"][0]["children"][0]["nodeId"] == "Op_InID":
                self.s.locations["for-in"].append(self.where(node))
            if nid == "ForEachLoopID":
                self.s.locations["for each"].append(self.where(node))
            if nid == "TryID":
                self.s.counts["try"] += 1
            if nid == "FinallyID":
                self.s.locations["finally"].append(self.where(node))
            if nid == "ThrowsStatementID":
                self.s.locations["throw"].append(self.where(node))
            if nid == "SwitchID":
                self.s.locations["switch"].append(self.where(node))
            for child in node["children"]:
                self.statement(child, node)
            return
        if nid in ("BreakID", "ContinueID", "NilID", "KeywordVarID", "KeywordFunctionID"):
            return
        self.type_of(node, parent)

    def unknown(self, reason):
        return ("unknown", reason)

    def type_of(self, node, parent):
        """式の型（宣言型だけから決まるもの）。("inst", 型)・("class", 型)・("method", 戻りの型)・("func", 名前)・("unknown", 理由)。"""
        nid = node["nodeId"]
        s = self.s
        if nid in ("VariableExpressionID", "VariableID"):
            self.statement(node, parent)
            return self.unknown("宣言")
        if nid in LITERAL_TYPES:
            for child in node["children"]:
                self.descend(child, node)
            return ("inst", LITERAL_TYPES[nid])
        if nid == "LiteralNullID":
            return self.unknown("null")
        if nid == "IdentifierID":
            return self.identifier(node, parent)
        if nid == "MemberAccessExpressionID":
            return self.member_access(node, parent)
        if nid == "ArrayIndexExpressionID":
            return self.index_access(node, parent)
        if nid == "FunctionCallID":
            return self.call(node, parent)
        if nid == "AnonymousFunctionID":
            self.anonymous_function(node)
            return ("inst", "Function")
        if nid == "TypedExpressionID":
            s.reference_type(node["name"], "式の中の型", self.info)
            return ("class", node["name"])
        if nid == "Op_AssignId":
            left = self.type_of(node["children"][0], node)
            self.type_of(node["children"][1], node)
            if parent is not None and parent["nodeId"] not in ("BlockID", "ContainerID"):
                s.counts["代入式の値の使用"] += 1
            return left if left[0] == "inst" else self.unknown("代入式の値")
        if nid == "Op_AddID" or nid == "Op_AddAssignID":
            left = self.type_of(node["children"][0], node)
            right = self.type_of(node["children"][1], node)
            category = self.add_category(left, right)
            s.counts[f"`+`・`+=`: {category}"] += 1
            return ("inst", "String") if category == "文字列の連結" else ("inst", "Number") if category == "数値の加算" else self.unknown("+ の結果")
        if nid in ARITHMETIC:
            for child in node["children"]:
                self.type_of(child, node)
            return ("inst", "Number")
        if nid in BOOLEAN_OPS:
            if nid == "Op_IsID":
                self.type_of(node["children"][0], node)
                right = node["children"][1]
                s.locations["is"].append(self.where(node) + " " + right.get("name", right["nodeId"]))
                if right["nodeId"] in ("IdentifierID", "TypedExpressionID"):
                    s.reference_type(right["name"], "is", self.info)
                else:
                    self.type_of(right, node)
                return ("inst", "Boolean")
            if nid in ("Op_EqualID", "Op_NotEqualID", "Op_StrictEqualID", "Op_StrictNotEqualID"):
                self.equality(node)
            for child in node["children"]:
                self.type_of(child, node)
            if nid == "Op_DeleteID":
                s.locations["delete"].append(self.where(node))
            if nid == "Op_InID" and parent is not None and parent["nodeId"] != "ContainerID":
                s.locations["in（演算子）"].append(self.where(node))
            return ("inst", "Boolean")
        if nid == "Op_AsID":
            self.type_of(node["children"][0], node)
            right = node["children"][1]
            s.locations["as"].append(self.where(node) + " " + right.get("name", right["nodeId"]))
            if right["nodeId"] in ("IdentifierID", "TypedExpressionID"):
                s.reference_type(right["name"], "as", self.info)
                return ("inst", right["name"])
            self.type_of(right, node)
            return self.unknown("as の結果")
        if nid in ("Op_LogicalAndID", "Op_LogicalOrID"):
            left = self.type_of(node["children"][0], node)
            right = self.type_of(node["children"][1], node)
            if not self.in_condition(node, parent):
                boolean = left == ("inst", "Boolean") and right == ("inst", "Boolean")
                key = "`&&`・`||` の値の使用（条件・`!`・別の `&&`・`||` の下にないもの）: " + ("両辺が Boolean と決まる" if boolean else "両辺の型が Boolean と決まらない")
                s.counts[key] += 1
                if not boolean:
                    s.locations["`&&`・`||` の値の使用（両辺の型が Boolean と決まらない）"].append(self.where(node))
            return left if left == right and left[0] == "inst" else self.unknown("&&・|| の結果")
        if nid == "TernaryExpressionID":
            self.type_of(node["children"][0], node)
            left = self.type_of(node["children"][1], node)
            right = self.type_of(node["children"][2], node)
            return left if left == right and left[0] == "inst" else self.unknown("三項の結果")
        if nid == "Op_TypeOfID":
            s.locations["typeof"].append(self.where(node))
            self.type_of(node["children"][0], node)
            return ("inst", "String")
        if nid == "SuperID":
            s.locations["super（呼出し以外）"].append(self.where(node))
            return self.unknown("super")
        if nid in ("E4XFilterID", "Op_AtID", "Op_DescendantsID", "NamespaceAccessExpressionID"):
            s.locations["E4X: " + nid].append(self.where(node))
            if nid == "E4XFilterID":
                self.type_of(node["children"][0], node)
                E4XFilterWalker(self).type_of(node["children"][1], node)
            elif nid != "Op_AtID":
                for child in node["children"]:
                    if child["nodeId"] != "IdentifierID":
                        self.type_of(child, node)
            return ("inst", "XMLList")
        if nid in ("ContainerID", "BlockID"):
            result = self.unknown("コンテナ")
            for child in node["children"]:
                result = self.type_of(child, node)
            return result
        if nid in ("Op_VoidID", "Op_CommaID", "Op_BitwiseNotID"):
            for child in node["children"]:
                self.type_of(child, node)
            return self.unknown(nid)
        s.locations["想定外の式の NodeID: " + nid].append(self.where(node))
        for child in node["children"]:
            self.statement(child, node)
        return self.unknown(nid)

    def descend(self, node, parent):
        """リテラルの中身（配列の要素・オブジェクトの値）を歩く。parent はリテラルのノードのまま渡す。"""
        if node["nodeId"] == "ContainerID":
            for child in node["children"]:
                self.descend(child, parent)
            return
        if node["nodeId"] == "ObjectLiteralValuePairID":
            key = node["children"][0]
            self.s.counts[f"オブジェクトリテラルのキー: {key['nodeId']}"] += 1
            self.type_of(node["children"][1], parent)
            return
        self.type_of(node, parent)

    @staticmethod
    def in_condition(node, parent):
        """`&&`・`||` の結果が真偽としてだけ使われる位置か（条件・`!`・別の `&&`・`||`・三項の条件）。"""
        if parent is None:
            return False
        pid = parent["nodeId"]
        if pid in ("ConditionalID", "WhileLoopID", "Op_LogicalNotID", "Op_LogicalAndID", "Op_LogicalOrID", "DoWhileLoopID"):
            return True
        if pid == "TernaryExpressionID" and parent["children"][0] is node:
            return True
        if pid == "ContainerID":
            return True  # for の条件（for の頭のコンテナ）
        return False

    @staticmethod
    def add_category(left, right):
        kinds = [value[1] if value[0] == "inst" else None for value in (left, right)]
        if "String" in kinds:
            return "文字列の連結"
        if all(kind in NUMERIC or kind == "Boolean" for kind in kinds):
            return "数値の加算"
        return "実行時に決まる"

    def equality(self, node):
        """`.constructor` との比較を数える。"""
        for index, child in enumerate(node["children"]):
            if child["nodeId"] == "MemberAccessExpressionID" and child["children"][1].get("name") == "constructor":
                other = node["children"][1 - index]
                self.s.constructor_compares[other.get("name", other["nodeId"])] += 1

    # ---- 識別子 ----
    def identifier(self, node, parent):
        name = node["name"]
        s = self.s
        kind, nargs = self.usage_kind(node, parent)
        if name == "this":
            if self.anonymous:
                s.anonymous["本体に this がある匿名関数の this"] += 1
                s.locations["匿名関数の本体の this"].append(self.where(node))
            if parent is None or parent["nodeId"] != "MemberAccessExpressionID" or parent["children"][0] is not node:
                s.counts["this の値の使用（メンバーアクセスの受け手以外）"] += 1
            return ("inst", self.info.name)
        if name == "arguments" and self.lookup_local(name) is None:
            s.locations["arguments"].append(self.where(node))
            return self.unknown("arguments")
        local = self.lookup_local(name)
        if local is not None:
            if kind == "call":
                s.invoke_callees[f"ローカル・引数（宣言型 {local}）"] += 1
            return ("inst", local)
        found, external = s.find_member(self.info.name, name)
        if found is not None:
            s.counts["this. を付けない自クラスのメンバー"] += 1
            return self.member_result(found, kind)
        if name in GLOBAL_CONSTANTS:
            s.globals[name]["read"] += 1
            return ("inst", GLOBAL_CONSTANTS[name]) if GLOBAL_CONSTANTS[name] else self.unknown("undefined")
        if name in GLOBAL_FUNCTIONS or name in FUNCTION_PACKAGE:
            entry = s.globals[name]
            if name in FUNCTION_PACKAGE:
                package = FUNCTION_PACKAGE[name]
                if package + "." + name not in self.info.imports and package + ".*" not in self.info.imports:
                    s.unresolved_types[f"{name}（{self.info.source} が {package} を import していない）"] += 1
            if kind == "call":
                entry["call"] += 1
                entry["argCounts"][nargs] += 1
            else:
                entry["read"] += 1
            return ("func", name)
        if s.type_kind(name) != "unknown":
            if parent is None or not (parent["nodeId"] == "MemberAccessExpressionID" and parent["children"][0] is node):
                s.class_values[name] += 1
                s.reference_type(name, "クラス値", self.info)
                s.locations["クラス値の使用"].append(self.where(node) + " " + name)
            return ("class", name)
        if external is not None:
            # 入力の鎖に無い裸の名前は、鎖の先の Flash の基底のメンバーとして数える。
            declared_in_api = s.flash_member(self, external, name, kind, nargs, self.info)
            return self.api_result(external, name, kind, s.api_type(external, name), declared=declared_in_api)
        s.unresolved_bare[name] += 1
        s.locations["解決できない裸の名前"].append(self.where(node) + " " + name)
        return self.unknown("解決できない裸の名前")

    def member_result(self, found, kind):
        what, _, declaration = found
        if what == "field":
            if kind == "call":
                self.s.invoke_callees[f"フィールド（宣言型 {declared(declaration)}）"] += 1
            return ("inst", declared(declaration))
        if kind != "call":
            self.s.counts["メソッドを値として読む（入力のクラス）"] += 1
        return ("method", declared(declaration), f"戻りの宣言型 {declared(declaration)}")

    def api_result(self, owner, name, kind, found_type, static=False, declared=True):
        reason = f"API{'(静的)' if static else ''}:{owner}.{name}" if declared else f"API に宣言のない名前:{owner}.{name}"
        if kind == "call":
            return ("method", found_type, reason + "()")
        return ("inst", found_type) if found_type else self.unknown(reason)

    # ---- メンバーアクセス ----
    def member_access(self, node, parent):
        s = self.s
        receiver_node, name_node = node["children"]
        kind, nargs = self.usage_kind(node, parent)
        receiver = self.type_of(receiver_node, node)
        if name_node["nodeId"] != "IdentifierID":
            s.odd_member_shapes[name_node["nodeId"]] += 1
            s.locations["メンバー名が識別子でないメンバーアクセス"].append(self.where(node) + " " + name_node["nodeId"])
            self.type_of(name_node, node)
            return self.unknown("メンバー名が識別子でない")
        name = name_node["name"]
        s.member_total += 1
        if name == "constructor":
            s.counts[".constructor の読取り"] += 1
        if receiver[0] == "class":
            owner = receiver[1]
            if s.type_kind(owner) == "input":
                s.locations["入力のクラスの静的アクセス"].append(self.where(node) + f" {owner}.{name}")
                return self.unknown("入力のクラスの静的アクセス")
            s.member_typed += 1
            static_owner = "Vector" if owner.startswith("Vector.<") else owner
            self.bump(s.static[static_owner][name], kind, nargs)
            s.type_refs[static_owner]["静的メンバーの受け手"] += 1
            return self.api_result(static_owner, name, kind, s.api_type(static_owner, name, static=True), static=True)
        if receiver[0] in ("method", "func"):
            # 関数値のメンバー（call・apply・length）。
            self.bump(s.instance["Function"][name], kind, nargs)
            s.member_typed += 1
            return self.api_result("Function", name, kind, None)
        if receiver[0] == "unknown" or receiver[1] in ("*", "Object", None):
            reason = receiver[1] if receiver[0] == "unknown" else f"宣言型 {receiver[1]}"
            s.dynamic_reasons[reason] += 1
            self.bump(s.dynamic_names[name], kind, nargs)
            return ("method", None, "動的な受け手のメソッドの結果") if kind == "call" else self.unknown("動的な受け手のメンバー")
        owner = receiver[1]
        owner_kind = s.type_kind(owner)
        if owner_kind == "input":
            found, external = s.find_member(owner, name)
            if found is not None:
                s.member_typed += 1
                return self.member_result(found, kind)
            if external is not None:
                s.member_typed += 1
                declared_in_api = s.flash_member(self, external, name, kind, nargs, s.classes[owner])
                return self.api_result(external, name, kind, s.api_type(external, name), declared=declared_in_api)
            s.undeclared_members[f"{owner}.{name}"] += 1
            s.locations["入力のクラスに宣言のないメンバー"].append(self.where(node) + f" {owner}.{name}")
            return self.unknown("入力のクラスに宣言のないメンバー")
        if owner_kind == "unknown":
            s.dynamic_reasons["解決できない型の名前"] += 1
            self.bump(s.dynamic_names[name], kind, nargs)
            return self.unknown("解決できない型の名前")
        s.member_typed += 1
        table_owner = "Vector" if owner_kind == "vector" else owner
        declared_in_api = s.flash_member(self, table_owner, name, kind, nargs, None)
        return self.api_result(table_owner, name, kind, s.api_type(owner, name), declared=declared_in_api)

    # ---- 添字 ----
    def index_access(self, node, parent):
        s = self.s
        receiver = self.type_of(node["children"][0], node)
        index = self.type_of(node["children"][1], node)
        kind, _ = self.usage_kind(node, parent)
        index_kind = index[1] if index[0] == "inst" and index[1] in ("int", "uint", "Number", "String") else "ほか"
        if receiver[0] == "inst" and receiver[1] is not None and receiver[1].startswith("Vector.<"):
            s.index_receivers[("Vector", kind, index_kind)] += 1
            return ("inst", receiver[1][len("Vector.<"):-1])
        if receiver[0] == "inst" and receiver[1] == "Array":
            s.index_receivers[("Array", kind, index_kind)] += 1
            return self.unknown("Array の要素")
        if receiver[0] == "inst" and receiver[1] not in ("*", "Object", None):
            s.index_receivers[(receiver[1] if s.type_kind(receiver[1]) != "input" else "入力のクラス", kind, index_kind)] += 1
            if s.type_kind(receiver[1]) == "input":
                s.locations["入力のクラスの実体への添字"].append(self.where(node) + f" {receiver[1]}")
            return self.unknown(f"{receiver[1]} への添字")
        s.index_receivers[("動的な受け手", kind, index_kind)] += 1
        return self.unknown("動的な受け手への添字")

    # ---- 呼出し ----
    def call(self, node, parent):
        s = self.s
        callee = node["children"][node["calleeIndex"]]
        arguments = children_of(node, "argumentsIndex")
        nargs = len(arguments)
        if node.get("newExpression"):
            result = self.construct(node, callee, nargs)
            for argument in arguments:
                self.type_of(argument, node)
            return result
        if callee["nodeId"] == "SuperID":
            _, external = s.chain(self.info.name)
            base = self.info.base
            if base is not None and base not in s.classes:
                s.super_calls[base][nargs] += 1
            s.counts["super(...) の呼出し"] += 1
            if not self.function.get("constructor"):
                s.locations["コンストラクターの外の super(...)"].append(self.where(node))
            else:
                body = self.body["children"]
                if body and body[0] is not node:
                    s.counts["super(...) が本体の先頭でないコンストラクター"] += 1
            for argument in arguments:
                self.type_of(argument, node)
            return self.unknown("super の呼出し")
        result = self.unknown("呼出しの結果")
        if callee["nodeId"] == "TypedExpressionID":
            s.reference_type(callee["name"], "Vector への変換の呼出し", self.info)
            element = callee["name"][len("Vector.<"):-1]
            shape = arguments[0]["nodeId"] if nargs == 1 else f"引数 {nargs} 個"
            s.vector_elements[element][f"変換 Vector.<T>(…) の引数: {shape}"] += 1
            result = ("inst", callee["name"])
        elif callee["nodeId"] == "IdentifierID" and self.lookup_local(callee["name"]) is None and s.find_member(self.info.name, callee["name"])[0] is None \
                and s.type_kind(callee["name"]) != "unknown":
            # クラス名の呼出し = キャスト（int(x)・Number(x)・String(x)・クラス名(x)）。
            name = callee["name"]
            s.casts[name] += 1
            s.reference_type(name, "キャスト（型名の呼出し）", self.info)
            if nargs != 1:
                s.locations["引数が1個でないキャスト"].append(self.where(node) + f" {name}({nargs})")
            result = ("inst", name) if name not in ("Object",) else self.unknown("Object(x)")
        else:
            target = self.type_of(callee, node)
            if target[0] == "method":
                result = ("inst", target[1]) if target[1] not in (None, "*", "Object", "void") else self.unknown(target[2])
            elif target[0] == "func":
                found = GLOBAL_FUNCTIONS.get(target[1]) or PACKAGE_FUNCTION_TYPES.get(target[1])
                result = ("inst", found) if found else self.unknown(f"最上位の関数 {target[1]} の結果")
            else:
                if callee["nodeId"] not in ("IdentifierID", "MemberAccessExpressionID"):
                    s.invoke_callees[f"式の値の呼出し（{callee['nodeId']}）"] += 1
                result = self.unknown("関数値の呼出しの結果")
        for argument in arguments:
            self.type_of(argument, node)
        return result

    def construct(self, node, callee, nargs):
        s = self.s
        if callee["nodeId"] == "TypedExpressionID":
            s.reference_type(callee["name"], "new", self.info)
            element = callee["name"][len("Vector.<"):-1]
            s.vector_elements[element][f"new の引数 {nargs} 個"] += 1
            s.constructors["Vector"][nargs] += 1
            return ("inst", callee["name"])
        if callee["nodeId"] == "IdentifierID" and self.lookup_local(callee["name"]) is None and s.find_member(self.info.name, callee["name"])[0] is None:
            name = callee["name"]
            kind = s.type_kind(name)
            if kind == "unknown":
                s.unresolved_types[name] += 1
                return self.unknown("解決できない型の new")
            s.reference_type(name, "new", self.info)
            if kind == "input":
                s.counts[f"new: 入力のクラス（{s.classes[name].kind}）"] += 1
                declared_count = len(children_of(s.classes[name].constructor, "parametersIndex")) if s.classes[name].constructor else 0
                if nargs > declared_count:
                    s.locations["宣言より多い引数の new"].append(self.where(node) + f" {name}")
            else:
                s.constructors[name][nargs] += 1
            return ("inst", name)
        target = self.type_of(callee, node)
        s.dynamic_new[callee["nodeId"] + (f"（{target[1]}）" if target[0] == "inst" else "")] += 1
        s.locations["クラス値からの new"].append(self.where(node))
        return self.unknown("クラス値からの new の結果")

    # ---- 匿名関数 ----
    def anonymous_function(self, node):
        s = self.s
        function = node["children"][0]
        s.anonymous["匿名関数"] += 1
        s.anonymous[f"匿名関数（{self.info.source}）"] += 1
        s.anonymous[f"引数 {len(children_of(function, 'parametersIndex'))} 個・戻りの宣言型 {declared(function)}"] += 1
        if self.anonymous:
            s.anonymous["匿名関数の中の匿名関数"] += 1
        FunctionWalker(s, self.info, function, outer=self).run()


class E4XFilterWalker(FunctionWalker):
    """E4X のフィルター `x.(式)` の中。裸の名前は XML の子要素でありうるので、解決できない名前として数えない。"""

    def __init__(self, outer):
        self.__dict__.update(outer.__dict__)

    def identifier(self, node, parent):
        if self.lookup_local(node["name"]) is None and self.s.find_member(self.info.name, node["name"])[0] is None:
            self.s.counts["E4X のフィルターの中の裸の名前"] += 1
            return self.unknown("E4X のフィルターの中の名前")
        return super().identifier(node, parent)


def analyze(corpus):
    survey = Survey()
    asts = survey.load(corpus)
    s = survey
    for source in sorted(asts):
        for node in walk(asts[source]):
            s.node_ids[node["nodeId"]] += 1
    for name in sorted(s.classes):
        info = s.classes[name]
        if info.base is not None:
            s.reference_type(info.base, "基底", info)
        for field in info.fields.values():
            s.reference_type(declared(field), "フィールドの宣言型", info)
            initializer = field.get("initializerIndex", -1)
            if initializer >= 0:
                value = field["children"][initializer]
                s.counts[f"フィールド初期化式: {value['nodeId']}"] += 1
        functions = list(info.methods.values()) + ([info.constructor] if info.constructor else [])
        for function in functions:
            FunctionWalker(s, info, function).run()
        if info.constructor is None:
            s.counts[f"コンストラクターのないクラス（{info.kind}）"] += 1
        else:
            body = info.constructor["children"][info.constructor["bodyIndex"]]
            if not any(n["nodeId"] == "FunctionCallID" and n["children"][n["calleeIndex"]]["nodeId"] == "SuperID" for n in walk(body)):
                s.counts[f"super(...) を書いていないコンストラクター（{info.kind}）"] += 1
    return survey


# ---- 集計の後処理 ----
def private_overlaps(s):
    """継承の鎖の中で、同じ名前の private が別のクラスの宣言（private かどうかを問わない）と重なるもの。"""
    rows = []
    for name in sorted(s.classes):
        infos, _ = s.chain(name)
        own = infos[0]
        for member_name, node in sorted({**own.fields, **own.methods}.items()):
            for ancestor in infos[1:]:
                other = ancestor.fields.get(member_name) or ancestor.methods.get(member_name)
                if other is None:
                    continue
                if node.get("namespace") == "private" or other.get("namespace") == "private":
                    rows.append({
                        "class": own.name, "member": member_name, "namespace": node.get("namespace"),
                        "what": "field" if member_name in own.fields else "method",
                        "ancestor": ancestor.name, "ancestorNamespace": other.get("namespace"),
                        "ancestorWhat": "field" if member_name in ancestor.fields else "method",
                    })
    return rows


def shadowed_members(s):
    """private でない同じ名前の再宣言（フィールドの重なり。override でないメソッドの重なり）。"""
    rows = []
    for name in sorted(s.classes):
        infos, _ = s.chain(name)
        own = infos[0]
        for member_name, node in sorted({**own.fields, **own.methods}.items()):
            if node.get("namespace") == "private":
                continue
            for ancestor in infos[1:]:
                other = ancestor.fields.get(member_name) or ancestor.methods.get(member_name)
                if other is None or other.get("namespace") == "private":
                    continue
                own_method = member_name in own.methods
                if own_method and member_name in ancestor.methods and "override" in node.get("modifiers", []):
                    continue
                rows.append(f"{own.name}.{member_name}（{'method' if own_method else 'field'}）↔ {ancestor.name}（{'method' if member_name in ancestor.methods else 'field'}）")
    return rows


def location_key(value):
    """`ファイル:行 補足` を、ファイル名・行の数値・補足の順に並べる。"""
    place, _, rest = value.partition(" ")
    source, _, line = place.rpartition(":")
    return (source, int(line), rest)


def entry_json(entry):
    result = {key: value for key, value in entry.items() if key != "argCounts"}
    result["argCounts"] = sorted(entry["argCounts"])
    return result


def build(s, manifest_sha):
    declared_anywhere = set()
    for info in s.classes.values():
        declared_anywhere.update(info.fields)
        declared_anywhere.update(info.methods)
    type_names = sorted(set(s.instance) | set(s.static) | set(s.constructors) | set(s.type_refs) | set(s.super_calls) | set(s.dynamic_props))
    extended = defaultdict(list)
    for info in s.classes.values():
        if info.base is not None and info.base not in s.classes:
            extended[info.base].append(info)
    reach = Counter()
    for info in s.classes.values():
        _, external = s.chain(info.name)
        reach[(external or "（基底なし）", info.kind)] += 1
    types = {}
    for name in type_names:
        types[name] = {
            "package": FLASH_TYPE_PACKAGE.get(name, ""),
            "kind": "flash" if name in FLASH_TYPE_PACKAGE else "builtin",
            "dynamic": name in DYNAMIC_API_TYPES,
            "references": dict(sorted(s.type_refs.get(name, {}).items())),
            "constructors": {str(count): n for count, n in sorted(s.constructors.get(name, {}).items())},
            "superArgCounts": {str(count): n for count, n in sorted(s.super_calls.get(name, {}).items())},
            "extendedBy": {kind: sum(1 for info in extended.get(name, []) if info.kind == kind) for kind in ("Logic", "Asset", "Deferred")
                           if any(info.kind == kind for info in extended.get(name, []))},
            "instance": {member: entry_json(entry) for member, entry in sorted(s.instance.get(name, {}).items())},
            "static": {member: entry_json(entry) for member, entry in sorted(s.static.get(name, {}).items())},
            "dynamicProperties": {member: entry_json(entry) for member, entry in sorted(s.dynamic_props.get(name, {}).items())},
        }
    dynamic = {name: entry_json(entry) for name, entry in sorted(s.dynamic_names.items())}
    return {
        "schemaVersion": 1,
        "sourceManifestSha256": manifest_sha,
        "fileCount": len(s.files),
        "lineCount": sum(entry["lines"] for entry in s.files),
        "classification": dict(sorted(Counter(info.kind for info in s.classes.values()).items())),
        "types": types,
        "globals": {name: entry_json(entry) for name, entry in sorted(s.globals.items())},
        "vectorElementTypes": {name: dict(sorted(usages.items())) for name, usages in sorted(s.vector_elements.items())},
        "externalBaseReach": {f"{base}/{kind}": count for (base, kind), count in sorted(reach.items())},
        "dynamicClasses": sorted(info.name for info in s.classes.values() if info.dynamic and info.kind != "Asset"),
        "dynamicAssetClassCount": sum(1 for info in s.classes.values() if info.dynamic and info.kind == "Asset"),
        "nodeIds": dict(sorted(s.node_ids.items())),
        "privateOverlaps": private_overlaps(s),
        "nonPrivateRedeclarations": shadowed_members(s),
        "memberAccess": {"total": s.member_total, "typed": s.member_typed, "dynamic": sum(s.dynamic_reasons.values())},
        "dynamicReasons": dict(sorted(s.dynamic_reasons.items(), key=lambda item: (-item[1], item[0]))),
        "dynamicNames": dynamic,
        "dynamicNamesNotDeclaredInInput": {name: entry for name, entry in dynamic.items() if name not in declared_anywhere},
        "indexReceivers": [{"receiver": receiver, "usage": usage, "index": index, "count": count}
                           for (receiver, usage, index), count in sorted(s.index_receivers.items())],
        "casts": dict(sorted(s.casts.items())),
        "constructorCompares": dict(sorted(s.constructor_compares.items())),
        "invokeCallees": dict(sorted(s.invoke_callees.items())),
        "dynamicNew": dict(sorted(s.dynamic_new.items())),
        "anonymousFunctions": dict(sorted(s.anonymous.items())),
        "defaultValues": dict(sorted(s.default_values.items())),
        "catchTypes": dict(sorted(s.catch_types.items())),
        "counts": dict(sorted(s.counts.items())),
        "unresolvedTypes": dict(sorted(s.unresolved_types.items())),
        "unresolvedBareNames": dict(sorted(s.unresolved_bare.items())),
        "undeclaredMembers": dict(sorted(s.undeclared_members.items())),
        "undeclaredNamesViaFlashBase": [{"source": source, "name": name, "count": count}
                                        for (source, name), count in sorted(s.undeclared_via_base.items())],
        "oddMemberShapes": dict(sorted(s.odd_member_shapes.items())),
        "locations": {key: sorted(values, key=location_key) for key, values in sorted(s.locations.items())},
    }


# ---- Markdown ----
def table(header, rows):
    lines = ["| " + " | ".join(header) + " |", "|" + "|".join("---" for _ in header) + "|"]
    lines += ["| " + " | ".join(str(cell).replace("|", "\\|") for cell in row) + " |" for row in rows]
    return "\n".join(lines)


def args_text(counts):
    return "・".join(str(count) for count in counts) if counts else "—"


def member_rows(members, via=True):
    rows = []
    for name, entry in members.items():
        row = [f"`{name}`", entry["read"], entry["write"], entry["call"], args_text(entry["argCounts"])]
        if via:
            row.append(entry.get("viaSubclass", 0))
        rows.append(row)
    return rows


def locations_text(report, key, limit=40):
    values = report["locations"].get(key, [])
    if not values:
        return "なし（0 件）"
    shown = "、".join(f"`{value}`" for value in values[:limit])
    return f"{len(values)} 件: {shown}" + ("" if len(values) <= limit else f" ほか {len(values) - limit} 件（全件は JSON の `locations`）")


def render(report):
    out = []
    add = out.append
    types = report["types"]
    add("# 原作の使用の集計（AS3機械変換の完成・段1 Task 1）")
    add("")
    add("> この資料は `tools/As3Transpiler/usage_survey.py` が作る。**手で編集しない。** 直すときは道具を直して作り直す。")
    add("> 機械可読の同じ内容は、隣の [`2026-11-30-as3-usage-survey.json`](2026-11-30-as3-usage-survey.json)。")
    add("")
    add("## 1. 入力と定義")
    add("")
    add(f"- 入力: `ffdec_export/script/scripts/` のうち `mx/` を除く {report['fileCount']} ファイル・{report['lineCount']} 行。")
    add(f"- 入力の指紋（frontend の `source-manifest.json` の SHA256。`mx/` を含む全入力の一覧）: `{report['sourceManifestSha256']}`")
    add("- 分類（生成器の `Classification` と同じ基準）: " + "、".join(f"{kind} {count}" for kind, count in report["classification"].items()) + "。")
    add("")
    add("### 定義と限界")
    add("")
    add("- **型の解決は宣言型だけ。** 受け手の型は、ローカル・引数・フィールドの宣言型、メソッドの戻りの宣言型、`new 型`・キャスト・リテラルの型、")
    add("  および道具の中の「API の宣言の表」（playerglobal の公開の宣言を、受け手の鎖の途中に出たメンバーだけ手で写したもの）から決める。")
    add("  代入された値を追う推論はしない。`*`・`Object`・注釈なし・`Array` の要素・表にないメンバーの結果は「型が決まらない」と数える。")
    add("- **入力のクラスを通した Flash のメンバー:** 受け手が入力のクラス（か `this`）で、名前が継承の鎖のどの入力のクラスにも宣言されていないとき、")
    add("  鎖の先の Flash の基底（`Sprite`・`MovieClip` ほか）のメンバーとして、その基底の表に数える（列「うち入力のクラス経由」）。")
    add("  表は受け手の静的な型で数える。`Sprite` の表の `x` は、`DisplayObject` が宣言するメンバーである（Flash の中の継承は分けていない）。")
    add("- **API に宣言のない名前:** 受け手が dynamic な API の型（`MovieClip`・`URLVariables`・`Array` ほか）で、名前が道具の中の API の宣言の表にないとき、")
    add("  その型の「追加の名前」の表に数える（型のメンバーの表に入れない）。dynamic は継承されないので、入力のクラスを通した名前は、")
    add("  そのクラス自身が `dynamic` と宣言されているときだけ追加の名前に数え、ほかは §8 の「宣言のない名前」に数える")
    add("  （基底が dynamic な `MovieClip` でも、dynamic でない派生の `Main` ほかの宣言のない名前は §8）。")
    add("- **読み・書き・呼出し:** 代入の左辺は書き、複合代入・増減は読みと書きの両方、呼出しの呼び先は呼出し（引数の数は実引数の個数）、")
    add("  ほかは読み。`delete` は書きに数える。メソッドを呼ばずに値として読むと、読みに数える。")
    add("- **動的な受け手:** 型が決まらない受け手のメンバーは、名前ごとに数える（§7）。実行時の受け手が Flash の型でありうるので、")
    add("  「入力のどのクラスにも宣言のない名前」の表（§7.2）は、Runtime の宣言の漏れを探す一覧として使う。")
    add("- **数えていないもの:** 式の中の演算の型の組合せ（`+` の3分類だけ数える）、Flash の型の中の継承の別、実行時の値。")
    add("- この集計は、生成器の受理・コンパイルの成立を示さない。")
    add("")
    add("## 2. 原作が継承する Flash の型")
    add("")
    add("入力のクラスが直接継承する、入力でない型。`super(...)` の引数の数は、その型を直接継承するクラスのコンストラクターの中の呼出しで数えた。")
    add("")
    rows = []
    for name, entry in types.items():
        if entry["extendedBy"]:
            rows.append([f"`{name}`", entry["package"] or "（最上位）", "、".join(f"{kind} {count}" for kind, count in entry["extendedBy"].items()),
                         "、".join(f"{count} 個: {n} 件" for count, n in entry["superArgCounts"].items()) or "—"])
    add(table(["型", "パッケージ", "直接継承するクラスの数", "`super(...)` の引数の数"], rows))
    add("")
    add("継承の鎖の先（入力のクラスが最後に行き着く入力でない基底）ごとのクラスの数:")
    add("")
    add(table(["鎖の先 / 分類", "クラスの数"], [[key, count] for key, count in report["externalBaseReach"].items()]))
    add("")
    add(f"`dynamic` なクラス: 資産のクラス {report['dynamicAssetClassCount']}、資産でないクラス {len(report['dynamicClasses'])}"
        + (f"（{'、'.join(report['dynamicClasses'])}）" if report["dynamicClasses"] else "") + "。")
    add("")
    add("## 3. Flash・組込みの型ごとの使用")
    add("")
    add("型の一覧（参照 = 宣言型・基底・`new`・キャスト・`is`・静的メンバーの受け手などの合計）:")
    add("")
    rows = []
    for name, entry in types.items():
        rows.append([f"`{name}`", entry["package"] or "（最上位）", sum(entry["references"].values()), len(entry["instance"]), len(entry["static"]),
                     "、".join(f"{count} 個: {n}" for count, n in entry["constructors"].items()) or "—"])
    add(table(["型", "パッケージ", "参照", "インスタンスメンバーの数", "静的メンバーの数", "`new` の引数の数: 件数"], rows))
    add("")
    for name, entry in types.items():
        if not entry["instance"] and not entry["static"] and not entry["dynamicProperties"]:
            continue
        add(f"### {name}" + (f"（{entry['package']}）" if entry["package"] else "") + ("（dynamic）" if entry["dynamic"] else ""))
        add("")
        if entry["references"]:
            add("参照: " + "、".join(f"{usage} {count}" for usage, count in entry["references"].items()) + "。")
            add("")
        if entry["instance"]:
            add(table(["インスタンスメンバー", "読み", "書き", "呼出し", "引数の数", "うち入力のクラス経由"], member_rows(entry["instance"])))
            add("")
        if entry["static"]:
            add(table(["静的メンバー", "読み", "書き", "呼出し", "引数の数"], member_rows(entry["static"], via=False)))
            add("")
        if entry["dynamicProperties"]:
            add("API に宣言のない名前（dynamic な実体の追加の名前。Runtime の型のメンバーとして宣言しない）:")
            add("")
            add(table(["追加の名前", "読み", "書き", "呼出し", "引数の数", "うち入力のクラス経由"], member_rows(entry["dynamicProperties"])))
            add("")
    add("### メンバーの使用がなく、型の名前だけが使われる型")
    add("")
    rows = [[f"`{name}`", entry["package"] or "（最上位）", "、".join(f"{usage} {count}" for usage, count in entry["references"].items())]
            for name, entry in types.items() if not entry["instance"] and not entry["static"] and not entry["dynamicProperties"]]
    add(table(["型", "パッケージ", "参照"], rows))
    add("")
    add("## 4. Vector の要素型と、最上位の関数・定数")
    add("")
    add(table(["`Vector.<T>` の T", "使い方: 件数"],
              [[f"`{name}`", "、".join(f"{usage} {count}" for usage, count in usages.items())] for name, usages in report["vectorElementTypes"].items()]))
    add("")
    add(table(["最上位の関数・定数", "読み", "呼出し", "引数の数"],
              [[f"`{name}`", entry["read"], entry["call"], args_text(entry["argCounts"])] for name, entry in report["globals"].items()]))
    add("")
    add("キャスト（型名の呼出し。`int(x)`・`Number(x)`・`String(x)`・クラス名`(x)`）:")
    add("")
    add(table(["型", "件数"], [[f"`{name}`", count] for name, count in report["casts"].items()]))
    add("")
    add("- 引数が1個でないキャスト: " + locations_text(report, "引数が1個でないキャスト"))
    add("")
    add("## 5. 添字")
    add("")
    add(table(["受け手", "使い方", "添字の型", "件数"], [[row["receiver"], row["usage"], row["index"], row["count"]] for row in report["indexReceivers"]]))
    add("")
    add("- 入力のクラスの実体への添字: " + locations_text(report, "入力のクラスの実体への添字"))
    add("")
    add("## 6. 言語の構文")
    add("")
    add("### 6.1 継承の鎖の中の private の重なり（設計 §4.4）")
    add("")
    overlaps = report["privateOverlaps"]
    if overlaps:
        add(f"{len(overlaps)} 件。")
        add("")
        add(table(["クラス", "メンバー", "種類・名前空間", "重なる基底", "基底の種類・名前空間"],
                  [[row["class"], f"`{row['member']}`", f"{row['what']}・{row['namespace']}", row["ancestor"], f"{row['ancestorWhat']}・{row['ancestorNamespace']}"]
                   for row in overlaps]))
    else:
        add("**0 件。** 継承の鎖の中で、private の宣言が、基底か派生の同じ名前の宣言（private かどうかを問わない）と重なるクラスはない。")
    add("")
    redeclared = report["nonPrivateRedeclarations"]
    add(f"private でない同じ名前の再宣言（フィールドの再宣言・`override` のないメソッドの再宣言）: {len(redeclared)} 件"
        + ("。" if not redeclared else ": " + "、".join(redeclared[:40]) + ("" if len(redeclared) <= 40 else " ほか") + "。"))
    add("")
    add("### 6.2 匿名関数")
    add("")
    add(table(["項目", "件数"], [[key, count] for key, count in report["anonymousFunctions"].items()]))
    add("")
    add("- 匿名関数の本体の `this`: " + locations_text(report, "匿名関数の本体の this"))
    add("- `arguments`: " + locations_text(report, "arguments"))
    add("- 可変長の引数（`...rest`）: " + locations_text(report, "可変長の引数（...rest）"))
    add("")
    add("### 6.3 引数の既定値の式")
    add("")
    add(table(["式の種類", "件数"], [[key, count] for key, count in report["defaultValues"].items()]))
    add("")
    add("### 6.4 例外・ループ・型の検査")
    add("")
    add("- try/catch（catch の節ごと）: " + locations_text(report, "try/catch"))
    add("- catch の宣言型: " + ("、".join(f"`{name}` {count}" for name, count in report["catchTypes"].items()) or "なし"))
    add("- finally: " + locations_text(report, "finally"))
    add("- throw: " + locations_text(report, "throw"))
    add("- for-in: " + locations_text(report, "for-in"))
    add("- for each: " + locations_text(report, "for each"))
    add("- switch: " + locations_text(report, "switch"))
    add("- `is`: " + locations_text(report, "is"))
    add("- `as`: " + locations_text(report, "as"))
    add("- `in`（演算子）: " + locations_text(report, "in（演算子）"))
    add("- `delete`: " + locations_text(report, "delete"))
    add("- `typeof`: " + locations_text(report, "typeof"))
    add("- `super`（`super(...)` の呼出し以外）: " + locations_text(report, "super（呼出し以外）"))
    add("- コンストラクターの外の `super(...)`: " + locations_text(report, "コンストラクターの外の super(...)"))
    add("")
    add("### 6.5 クラス値・関数値")
    add("")
    add("`.constructor` と比べる相手（`==`・`!=` の反対側の式）:")
    add("")
    add(table(["相手", "件数"], [[f"`{name}`", count] for name, count in report["constructorCompares"].items()]))
    add("")
    add("関数値の呼出しの呼び先:")
    add("")
    add(table(["呼び先", "件数"], [[key, count] for key, count in report["invokeCallees"].items()]))
    add("")
    add("- クラス値からの `new`（`new` の対象が型の名前でない）: " + locations_text(report, "クラス値からの new")
        + ("。対象の式: " + "、".join(f"{key} {count}" for key, count in report["dynamicNew"].items()) if report["dynamicNew"] else ""))
    add("- クラス名を値として使う式（キャスト・`new`・`is`・`as`・静的メンバーの受け手以外）: " + locations_text(report, "クラス値の使用"))
    add("- 入力のクラスの静的アクセス: " + locations_text(report, "入力のクラスの静的アクセス"))
    add("- 宣言より多い引数の `new`: " + locations_text(report, "宣言より多い引数の new"))
    add("")
    add("### 6.6 E4X・想定外の形")
    add("")
    for key in sorted(report["locations"]):
        if key.startswith("E4X: ") or key.startswith("想定外の式の NodeID: "):
            add(f"- {key}: " + locations_text(report, key, limit=12))
    add("- メンバー名が識別子でないメンバーアクセス: " + locations_text(report, "メンバー名が識別子でないメンバーアクセス", limit=12))
    add("")
    add("### 6.7 そのほかの件数")
    add("")
    add(table(["項目", "件数"], [[key, count] for key, count in report["counts"].items()]))
    add("")
    add("### 6.8 AST の NodeID ごとの件数（全種）")
    add("")
    add(table(["NodeID", "件数"], [[f"`{name}`", count] for name, count in report["nodeIds"].items()]))
    add("")
    add("## 7. 動的な受け手")
    add("")
    access = report["memberAccess"]
    add(f"メンバーアクセス {access['total']} 件のうち、受け手の型が決まるもの {access['typed']} 件、決まらないもの {access['dynamic']} 件"
        f"（残り {access['total'] - access['typed'] - access['dynamic']} 件は、入力のクラスの静的アクセス・宣言のないメンバーなど §8 に出るもの）。")
    add("")
    add("### 7.1 受け手の型が決まらない理由")
    add("")
    add(table(["理由", "件数"], [[key, count] for key, count in report["dynamicReasons"].items()]))
    add("")
    add("### 7.2 動的な受け手のメンバーの名前のうち、入力のどのクラスにも宣言のないもの")
    add("")
    add("実行時の受け手は、Flash・組込みの型か、`dynamic` な実体（Object・Array・MovieClip ほか）の追加の名前である。")
    add("")
    add(table(["名前", "読み", "書き", "呼出し", "引数の数"], member_rows(report["dynamicNamesNotDeclaredInInput"], via=False)))
    add("")
    add(f"入力のクラスに宣言のある名前（{len(report['dynamicNames']) - len(report['dynamicNamesNotDeclaredInInput'])} 種）は、JSON の `dynamicNames` に全件ある。")
    add("")
    add("## 8. 解決できなかったもの")
    add("")
    add("- 解決できない型の名前: " + ("、".join(f"`{name}` {count}" for name, count in report["unresolvedTypes"].items()) or "なし（0 件）"))
    add("- 解決できない裸の名前（ローカル・自クラスと基底のメンバー・クラス名・最上位の関数と定数のどれでもなく、Flash の基底もないクラスの中の名前）: "
        + ("、".join(f"`{name}` {count}" for name, count in report["unresolvedBareNames"].items()) or "なし（0 件）"))
    add("- 入力のクラスに宣言のないメンバー（鎖の先に Flash の基底がないクラスの実体の、宣言のない名前）: "
        + ("、".join(f"`{name}` {count}" for name, count in report["undeclaredMembers"].items()) or "なし（0 件）"))
    add("- 入力のクラス（dynamic でない）にも、鎖の先の Flash の基底の API にも宣言のない名前（関数のローカル・引数でもない）: "
        + ("、".join(f"`{row['name']}`（{row['source']}）{row['count']}" for row in report["undeclaredNamesViaFlashBase"]) or "なし（0 件）"))
    add("")
    return "\n".join(out) + "\n"


def main():
    sys.setrecursionlimit(20000)  # 長い `+` の鎖の AST は深い
    parser = argparse.ArgumentParser(description="原作の使用の集計")
    parser.add_argument("--corpus", type=Path, help="保存済みの frontend survey の出力。省くと原作を fresh に解析する")
    parser.add_argument("--cache", type=Path, default=DEFAULT_CACHE)
    parser.add_argument("--output-md", type=Path, default=DOC_MD)
    parser.add_argument("--output-json", type=Path, default=DOC_JSON)
    args = parser.parse_args()
    if args.corpus is None:
        args.cache.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=args.cache) as directory:
            run_survey(SOURCES, Path(directory), args.cache)
            return write(Path(directory), args)
    return write(args.corpus, args)


def write(corpus, args):
    manifest_sha = json.loads((corpus / "survey.json").read_text(encoding="utf-8"))["sourceManifestSha256"]
    report = build(analyze(corpus), manifest_sha)
    args.output_json.parent.mkdir(parents=True, exist_ok=True)
    args.output_md.parent.mkdir(parents=True, exist_ok=True)
    args.output_json.write_text(json.dumps(report, ensure_ascii=False, indent=1, sort_keys=False) + "\n", encoding="utf-8", newline="\n")
    args.output_md.write_text(render(report), encoding="utf-8", newline="\n")
    print(f"集計しました: {report['fileCount']} ファイル、型 {len(report['types'])}、出力 {args.output_md}・{args.output_json}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
